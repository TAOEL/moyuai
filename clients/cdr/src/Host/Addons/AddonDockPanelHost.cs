using Moyu.Cdr.Host.WebView;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Host.NativePanels;
using Moyu.Cdr.Host.NativePanels.Fluent;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Infrastructure.Shell;
using Moyu.Cdr.Core.Tools.SmartTranslate;
using Moyu.Cdr.Shared;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Shapes;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;

namespace Moyu.Cdr.Host.Addons
{
    internal sealed class AddonDockPanelHost : Docking.IDockPanelHost, IFloatingDockHost
    {
        private const double DockIconHorizontalWidth = 474;
        private const double DockIconHorizontalHeight = 44;
        private const double DockIconVerticalWidth = 88;
        private const double DockIconVerticalHeight = 224;
        private const double DockTextHorizontalWidth = 474;
        private const double DockTextHorizontalHeight = 44;
        private const double DockTextVerticalWidth = 88;
        private const double DockTextVerticalHeight = 236;
        private const double DockFrameThickness = 36;
        private const double DockButtonSize = 30;
        private const double DockTextButtonWidth = 58;
        private const double DockTextVerticalButtonWidth = 72;
        private const double DockIconSize = 18;
        private const double DockCornerRadius = 6;
        private const double DockFrameOuterVerticalMargin = 4;
        private const double DockDesktopEdgeGap = 6;
        // 折叠态宽度按 5 个按钮算：品牌、工作台、启动台、AI、打开文档目录都要露出来。
        private const int DockCollapsedVisibleButtonCount = 5;
        private const int DockCollapsedVisibleSeparatorCount = 2;
        private const int MaxLauncherPinnedDockItems = 6;
        private const int MaxLauncherRecentDockItems = 4;
        private const double LauncherPanelWidth = 680;
        private const double LauncherPanelHeight = 420;
        private const double LauncherPanelMaxHeight = 600;
        private const int LauncherHotKeyId = 0x5141;
        private const double DockPeekSize = 10;
        private const double DockEdgeMargin = 8;
        private const double DockSnapDistance = 18;
        private const double DockPointerSnapDistance = 48;
        private const double PanelWidth = 320;
        private const double PanelHeight = 520;
        private const double ChatPanelWidth = 360;
        private const double ChatPanelHeight = 520;
        private const double BrandMainPanelFullWidth = 800;
        private const double BrandMainPanelTwoColumnWidth = 800;
        private const double BrandMainPanelDetailWidth = 560;
        private const double BrandAiModelDialogWidth = 560;
        private const double BrandMainPanelHeight = 720;
        private const double BrandMainPanelTopDragHeight = 58;
        private const double BrandCaptionButtonBlockInset = 3;
        private const int BrandHeroCardsPerPage = 2;
        private const int BrandHeroSlideStep = 1;
        private const double BrandHeroCardGap = 12;
        private const double BrandHeroCardCornerRadius = 8;
        private const double BrandHeroDotSize = 5;
        private const double BrandHeroDotHitSize = 14;
        private const double BrandHeroDotBottomOffset = 4;
        private const double BrandSidebarCollapsedWidth = 220;
        private const double BrandMiddleColumnWidth = 220;
        private const int HiddenWebViewWarmRetentionMs = 60000;
        private const string BrandAiApiFormatOpenAi = "OpenAI 兼容";
        [ThreadStatic]
        private static bool _iconParkFilledStyle;

        [ThreadStatic]
        private static double _iconParkStrokeThickness;

        private readonly WebView2Manager? _webView2Manager;
        private readonly ILogger _logger;
        private readonly IPluginConfigStore _configStore;
        private readonly PluginConfig _config;
        private readonly Docking.MoyuDockPanel _panel;
        private readonly Window _dockWindow;
        private readonly Window _panelWindow;
        private Window? _aiAssistantWindow;
        private readonly List<Border> _dockSeparators = new List<Border>();
        private readonly Button _brandButton;
        private readonly Button _launcherButton;
        private readonly Button _aiButton;
        private readonly Button _closeButton;
        private readonly Button _dockLockButton;
        private readonly Button _dockExpandButton;
        private readonly Button _openDocumentFolderButton;
        private Grid? _dockRoot;
        private Border? _dockFrame;
        private Popup? _brandPopup;
        private Border? _brandPopupFrame;
        private Window? _brandPanelWindow;
        private Window? _launcherWindow;
        private Border? _brandPanelFrame;
        private StackPanel? _launcherPinnedHost;
        private StackPanel? _launcherRecentDockHost;
        private StackPanel? _launcherContentHost;
        private StackPanel? _launcherSideHost;
        private TextBox? _launcherSearchBox;
        private TextBox? _brandSearchBox;
        private WrapPanel? _launcherRecentPanel;
        private WrapPanel? _launcherAllPanel;
        private WrapPanel? _launcherPinnedPanel;
        private WrapPanel? _launcherFavoritePanel;
        private Border? _launcherDragIndicator;
        private Popup? _launcherDragPreviewPopup;
        private Border? _launcherDragPreviewFrame;
        private string? _launcherDragPreviewKey;
        private string? _launcherDragSourceKey;
        private string? _launcherFixedDragKey;
        private Point _launcherFixedDragStartPoint;
        private Point _launcherFixedDragPointerOffset;
        private bool _launcherFixedDragActive;
        private Border? _launcherFixedDraggedElement;
        private Border? _launcherFixedDragHoverElement;
        private bool _launcherFixedDraggedSourceVisualApplied;
        private bool _launcherSuppressNextLaunch;
        private bool _launcherContextMenuOpen;
        private HwndSource? _dockHwndSource;
        private bool _launcherHotKeyRegistered;
        private readonly List<Button> _launcherPinnedButtons = new List<Button>();
        private readonly List<LauncherTool> _launcherTools = CreateLauncherTools();
        private ColumnDefinition? _brandSidebarColumn;
        private ColumnDefinition? _brandMiddleColumn;
        private Grid? _brandBodyLayer;
        private Border? _brandSidebarFrame;
        private Border? _brandContentFrame;
        private Border? _brandContentInsetFrame;
        private Grid? _brandContentLayer;
        private StackPanel? _brandContentHost;
        private FrameworkElement? _brandPanelHeader;
        private Button? _brandPanelPinButton;
        private Button? _brandPanelCollapseButton;
        private Button? _brandPanelCloseButton;
        private Window? _brandPanelSectionDropdownWindow;
        private FrameworkElement? _brandPanelTitleSelectorRoot;
        private System.Windows.Threading.DispatcherTimer? _brandPanelSectionPopupCloseTimer;
        private bool _brandPanelSectionPopupSelecting;
        private BrandPanelSection _brandActiveSection = BrandPanelSection.UserCenter;
        private BrandMainModule _brandMainModule = BrandMainModule.AppCenter;
        private BrandPersonalPage _brandPersonalPage = BrandPersonalPage.Account;
        private string? _brandSelectedToolKey;
        private string? _brandSelectedCategoryTitle;
        private string _brandSearchQuery = string.Empty;
        private string? _brandAiModelDrawerEditingId;
        private string? _brandAiModelDrawerExpandedProvider;
        private BrandAiProviderTemplate? _brandAiModelDialogEntryProvider;
        private bool _brandAiModelDrawerAdvancedOpen;
        private bool _brandAiModelDialogCustomMode;
        private Window? _brandAiModelDialogWindow;
        private BrandAiModelDialogPage _brandAiModelDialogPage = BrandAiModelDialogPage.Home;
        private int _brandHeroSlideIndex;
        private int _brandHeroSlideDirection = 1;
        private int _brandHeroAutoDirection = 1;
        private System.Windows.Threading.DispatcherTimer? _brandHeroAutoTimer;
        private bool _brandHeroDragActive;
        private bool _brandHeroDragging;
        private Point _brandHeroDragStartPoint;
        private DateTime _brandHeroDragStartTime;
        private double _brandHeroDragBaseX;
        private double _brandHeroSlideWidth;
        private TranslateTransform? _brandHeroTrackTransform;
        private Panel? _brandHeroPageHost;
        private BrandHeroSlidePage[] _brandHeroPages = Array.Empty<BrandHeroSlidePage>();
        private readonly List<Button> _brandHeroDotButtons = new List<Button>();
        private readonly List<Button> _brandSidebarButtons = new List<Button>();
        private readonly List<Button> _brandMiddleButtons = new List<Button>();
        private Border? _brandQuickToolbarFrame;
        private Border? _brandQuickToolbarDivider;
        private Button? _brandThemeButton;
        private Border? _brandThemeSunSlot;
        private Border? _brandThemeMoonSlot;
        private readonly List<Button> _brandToolbarQuickButtons = new List<Button>();
        private Button? _brandDockLockButton;
        private Button? _brandDockExpandButton;
        private Button? _brandDockHideButton;
        private bool _dockMovementLocked;
        private bool _brandSidebarCollapsed;
        private BrandPanelLayoutMode _brandPanelLayoutMode = BrandPanelLayoutMode.Full;
        private StackPanel? _dockStack;
        private bool _disposed;
        private string _uiMode = "dock";
        private bool _isLightTheme;
        private bool _isPanelDragging;
        private double _panelDragStartScreenX;
        private double _panelDragStartScreenY;
        private double _panelDragStartLeft;
        private double _panelDragStartTop;
        private bool _isDockDragging;
        private bool _dockDragStarted;
        private NativePoint _dockDragStartPoint;
        private double _dockDragStartLeft;
        private double _dockDragStartTop;
        private DockOrientation _dockOrientation = DockOrientation.Horizontal;
        private DockDisplayMode _dockDisplayMode = DockDisplayMode.IconText;
        private DockAutoHideEdge _dockAutoHideEdge = DockAutoHideEdge.None;
        private bool _dockHiddenToEdge;
        private EventHandler? _pendingPanelNavigationCompletedHandler;
        private System.Windows.Threading.DispatcherTimer? _pendingPanelRevealTimer;
        private System.Windows.Threading.DispatcherTimer? _hiddenWebViewReleaseTimer;
        private string _hiddenWebViewReleaseReason = string.Empty;

        public AddonDockPanelHost(WebView2Manager? webView2Manager, ILogger logger)
        {
            _webView2Manager = webView2Manager;
            _logger = logger;
            _configStore = new JsonPluginConfigStore(logger: logger);
            _config = _configStore.Load();
            _isLightTheme = string.Equals(_config.FloatingDock.ThemeMode, "Light", StringComparison.OrdinalIgnoreCase);
            NativePanelResourceLoader.SetTheme(_isLightTheme ? NativePanelThemeMode.Light : NativePanelThemeMode.Dark);
            _dockDisplayMode = ParseDockDisplayMode(_config.FloatingDock.DisplayMode);
            _dockDisplayMode = DockDisplayMode.Icon;
            _config.FloatingDock.DisplayMode = "Icon";
            _dockOrientation = DockOrientation.Horizontal;
            _config.FloatingDock.Orientation = "Horizontal";
            _panel = new Docking.MoyuDockPanel(webView2Manager, showInitialContent: false);
            _panelWindow = CreatePanelWindow(_panel);
            _panelWindow.Closing += OnPanelClosing;

            var dockContent = CreateDockContent(out var brandButton, out var launcherButton, out var aiButton, out var closeButton, out var dockLockButton, out var dockExpandButton, out var openDocumentFolderButton);
            _dockWindow = CreateDockWindow(dockContent);
            _dockWindow.Closing += OnDockClosing;
            _dockWindow.SourceInitialized += OnDockSourceInitialized;
            _panelWindow.SourceInitialized += (sender, args) => ApplyDwmRoundedCorners(_panelWindow);
            _brandButton = brandButton;
            _launcherButton = launcherButton;
            _aiButton = aiButton;
            _closeButton = closeButton;
            _dockLockButton = dockLockButton;
            _dockExpandButton = dockExpandButton;
            _openDocumentFolderButton = openDocumentFolderButton;

            _brandButton.Click += (sender, args) => ToggleBrandPopup();
            _launcherButton.Click += (sender, args) => ToggleLauncherPanel();
            _aiButton.Click += (sender, args) => ShowAiAssistant();
            _dockLockButton.Click += (sender, args) => ToggleDockMovementLock();
            _dockExpandButton.Click += (sender, args) => ToggleDockExpandedMode();
            _closeButton.Click += (sender, args) => CloseDockFromNavigation();
            _openDocumentFolderButton.Click += async (sender, args) => await OpenCurrentDocumentFolderAsync();
            TryAttachToCorelOwner(_panelWindow);
            TryAttachToCorelOwner(_dockWindow);
            RefreshLauncherPinnedDockButtons();
            RefreshLauncherRecentDockButtons();
            UpdateDockTheme();
            UpdateDockActiveState();

            // T4-09/A+C：Dock 第一次打开就算“启动”了——先静默查一次更新，之后每 4 小时轮询。
            // 发现新版本时右下角弹一张非模态卡片；失败一律静默，不打扰画图。
            Moyu.Cdr.Host.Updates.MoyuUpdateNotifier.EnsureWired(Moyu.Cdr.Host.Updates.MoyuUpdateWatcher.Current);
            Moyu.Cdr.Host.Updates.MoyuUpdateWatcher.Current.EnsureStarted(_dockWindow.Dispatcher);
        }

        public bool IsVisible => !_disposed && _dockWindow.IsVisible;
        public string DiagnosticHostKind => "CorelAddonSplitFloatingDock";
        public string? DiagnosticAdapterType => null;
        public bool DiagnosticIsAttached => IsVisible;

        public void Show()
        {
            ThrowIfDisposed();
            if (!_dockWindow.IsVisible)
            {
                PositionDockWindow();
                _dockWindow.Show();
            }

            _dockWindow.Activate();
        }

        public void Hide()
        {
            ThrowIfDisposed();
            CloseBrandPopup();
            StopBrandHeroAutoTimer();
            _aiAssistantWindow?.Hide();
            _brandPanelWindow?.Hide();
            HidePanelWindowAndReleaseWebView("floating dock hidden");
            _dockWindow.Hide();
        }

        public void ShowWebView()
        {
            ThrowIfDisposed();
            _logger.Info("Addon split floating WebView2 main panel is disabled.");
        }

        public void ShowFallback()
        {
            ThrowIfDisposed();
            _panel.ShowFallback();
        }

        public void SetUiMode(string mode)
        {
            ThrowIfDisposed();
            var nextMode = string.Equals(mode, "panel", StringComparison.OrdinalIgnoreCase) ? "panel" : "dock";
            if (string.Equals(_uiMode, nextMode, StringComparison.Ordinal))
            {
                if (nextMode == "panel" && !_panelWindow.IsVisible)
                {
                    EnsureWebPanelAttached();
                    ShowPanelWindow();
                }
                else if (nextMode == "dock" && _panelWindow.IsVisible)
                {
                    HidePanelWindowAndReleaseWebView("ui mode switched to dock");
                }

                return;
            }

            _uiMode = nextMode;
            if (nextMode == "panel")
            {
                EnsureWebPanelAttached();
                ShowPanelWindow();
            }
            else
            {
                HidePanelWindowAndReleaseWebView("ui mode switched to dock");
            }

            KeepAboveCorel(_dockWindow);
            _logger.Info("Addon split floating dock UI mode switched to: " + _uiMode);
        }

        public void SetThemeMode(string theme)
        {
            ThrowIfDisposed();
            var isLightTheme = string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase);
            var nativeTheme = isLightTheme ? NativePanelThemeMode.Light : NativePanelThemeMode.Dark;
            if (_isLightTheme == isLightTheme)
            {
                if (NativeToolWindowManager.Theme != nativeTheme)
                {
                    NativeToolWindowManager.SetTheme(nativeTheme);
                }

                return;
            }

            _isLightTheme = isLightTheme;
            _config.FloatingDock.ThemeMode = _isLightTheme ? "Light" : "Dark";
            _configStore.Save(_config);
            NativeToolWindowManager.SetTheme(nativeTheme);
            UpdateDockTheme();
            UpdateDockActiveState();
            UpdateAiAssistantTheme();
            UpdateBrandPanelTheme();
            _logger.Info("Addon split floating dock theme synced: " + (_isLightTheme ? "light" : "dark"));
        }

        public void SetDockPreferences(string displayMode, string orientation)
        {
            ThrowIfDisposed();
            var nextDisplayMode = ParseDockDisplayMode(displayMode);
            var nextOrientation = DockOrientation.Horizontal;
            if (_dockDisplayMode == nextDisplayMode && _dockOrientation == nextOrientation)
            {
                return;
            }

            _dockDisplayMode = nextDisplayMode;
            _dockOrientation = nextOrientation;
            _config.FloatingDock.DisplayMode = _dockDisplayMode == DockDisplayMode.IconText ? "IconText" : "Icon";
            _config.FloatingDock.Orientation = "Horizontal";
            _configStore.Save(_config);
            ApplyDockLayout();
            UpdateDockActiveState();
            ShowDockFromEdge();
            _logger.Info("Addon split floating dock preferences synced: " + _config.FloatingDock.DisplayMode + "/" + _config.FloatingDock.Orientation);
        }

        public void SetSurfaceKind(string kind)
        {
            ThrowIfDisposed();
            var isChat = string.Equals(kind, "aiChat", StringComparison.OrdinalIgnoreCase);
            var isToolFloat = string.Equals(kind, "toolFloat", StringComparison.OrdinalIgnoreCase);
            var width = isChat ? ChatPanelWidth : PanelWidth;
            var height = isChat ? ChatPanelHeight : PanelHeight;
            if (Math.Abs(_panelWindow.Width - width) < 0.5 && Math.Abs(_panelWindow.Height - height) < 0.5)
            {
                return;
            }

            _panelWindow.Width = width;
            _panelWindow.Height = height;
            _panelWindow.MinWidth = width;
            _panelWindow.MinHeight = height;
            MovePanelWindow(_panelWindow.Left, _panelWindow.Top);
            _logger.Info("Addon split floating panel surface switched to: " + (isToolFloat ? "toolFloat" : isChat ? "aiChat" : "panel"));
        }

        public void NotifyPanelReady()
        {
            ThrowIfDisposed();
            _panelWindow.Dispatcher.BeginInvoke(new Action(() => RevealPanelWindow("web ui ready")));
        }

        public void ShowAiAssistant()
        {
            ThrowIfDisposed();
            var window = EnsureAiAssistantWindow();
            if (!window.IsVisible)
            {
                PositionAiAssistantWindow(window);
                window.Show();
            }

            KeepAboveCorel(window);
            UpdateDockActiveState();
            _logger.Info("Addon split floating native AI assistant opened.");
        }

        public void ShowNativeTool(string key, string title)
        {
            ThrowIfDisposed();
            var nativeTheme = _isLightTheme ? NativePanelThemeMode.Light : NativePanelThemeMode.Dark;
            if (NativeToolWindowManager.Theme != nativeTheme)
            {
                NativeToolWindowManager.SetTheme(nativeTheme);
            }

            NativeToolWindowManager.OpenTool(key, string.IsNullOrWhiteSpace(title) ? "工具" : title, _panelWindow);
            BringAboveCorel(_dockWindow);
            BringAboveCorel(_panelWindow);
            _logger.Info("Addon split floating native tool opened: " + key);
        }

        public void BeginPanelDrag(double screenX, double screenY)
        {
            ThrowIfDisposed();
            if (!_panelWindow.IsVisible)
            {
                return;
            }

            _isPanelDragging = true;
            _panelDragStartScreenX = screenX;
            _panelDragStartScreenY = screenY;
            _panelDragStartLeft = _panelWindow.Left;
            _panelDragStartTop = _panelWindow.Top;
        }

        public void MovePanelDrag(double screenX, double screenY)
        {
            ThrowIfDisposed();
            if (!_isPanelDragging || !_panelWindow.IsVisible)
            {
                return;
            }

            var nextLeft = _panelDragStartLeft + screenX - _panelDragStartScreenX;
            var nextTop = _panelDragStartTop + screenY - _panelDragStartScreenY;
            MovePanelWindow(nextLeft, nextTop);
        }

        public void EndPanelDrag()
        {
            ThrowIfDisposed();
            _isPanelDragging = false;
        }

        public void Dispose()
        {
            var dispatcher = _dockWindow.Dispatcher;
            if (!dispatcher.CheckAccess())
            {
                DisposeOnDispatcher(dispatcher);
                return;
            }

            DisposeOnUiThread();
        }

        private void DisposeOnDispatcher(System.Windows.Threading.Dispatcher dispatcher)
        {
            if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
            {
                _disposed = true;
                _logger.Info("Addon split floating dispose skipped because WPF dispatcher is shutting down.");
                return;
            }

            try
            {
                dispatcher.Invoke(
                    new Action(DisposeOnUiThread),
                    System.Windows.Threading.DispatcherPriority.Send,
                    TimeSpan.FromSeconds(2));
            }
            catch (TimeoutException ex)
            {
                _disposed = true;
                _logger.Warn("Addon split floating dispose dispatcher invoke timed out during host shutdown: " + ex.Message);
            }
            catch (Exception ex)
            {
                _disposed = true;
                _logger.Error("Addon split floating dispose dispatcher invoke failed.", ex);
            }
        }

        private void DisposeOnUiThread()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CancelPendingPanelReveal();
            CancelHiddenWebViewRelease();
            _dockWindow.Closing -= OnDockClosing;
            _dockWindow.SourceInitialized -= OnDockSourceInitialized;
            _panelWindow.Closing -= OnPanelClosing;
            UnregisterLauncherHotKey();
            if (_aiAssistantWindow != null)
            {
                _aiAssistantWindow.Closing -= OnAiAssistantClosing;
                _aiAssistantWindow.Content = null;
            }

            if (_brandPanelWindow != null)
            {
                _brandPanelWindow.Closing -= OnBrandPanelClosing;
                _brandPanelWindow.Content = null;
            }

            if (_brandPanelSectionDropdownWindow != null)
            {
                _brandPanelSectionDropdownWindow.Content = null;
            }

            if (_launcherWindow != null)
            {
                _launcherWindow.Closing -= OnLauncherClosing;
                _launcherWindow.Deactivated -= OnLauncherDeactivated;
                _launcherWindow.Content = null;
            }

            _dockWindow.Content = null;
            _panelWindow.Content = null;

            if (_aiAssistantWindow != null)
            {
                TryCloseWindow(_aiAssistantWindow, "ai assistant");
            }

            if (_brandPanelWindow != null)
            {
                TryCloseWindow(_brandPanelWindow, "brand panel");
            }

            if (_brandPanelSectionDropdownWindow != null)
            {
                TryCloseWindow(_brandPanelSectionDropdownWindow, "brand section dropdown");
            }

            if (_launcherWindow != null)
            {
                TryCloseWindow(_launcherWindow, "launcher");
            }

            TryCloseWindow(_panelWindow, "panel");
            TryCloseWindow(_dockWindow, "dock");
        }

        private Window CreateDockWindow(object content)
        {
            return new Window
            {
                Title = "墨鱼 for CDR Dock",
                Content = content,
                Width = GetDockWidth(),
                Height = GetDockHeight(),
                MinWidth = DockIconVerticalWidth,
                MinHeight = DockIconVerticalWidth,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = false
            };
        }

        private static Window CreatePanelWindow(object content)
        {
            return new Window
            {
                Title = "墨鱼 for CDR Panel",
                Content = content,
                Width = PanelWidth,
                Height = PanelHeight,
                MinWidth = PanelWidth,
                MinHeight = PanelHeight,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(Color.FromRgb(30, 30, 30)),
                Topmost = false
            };
        }

        private Window EnsureAiAssistantWindow()
        {
            if (_aiAssistantWindow != null)
            {
                return _aiAssistantWindow;
            }

            var window = new Window
            {
                Title = "墨鱼 AI 助手",
                Width = ChatPanelWidth,
                Height = ChatPanelHeight,
                MinWidth = ChatPanelWidth,
                MinHeight = ChatPanelHeight,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = false
            };
            window.Content = CreateAiAssistantContent(window);
            window.Closing += OnAiAssistantClosing;
            window.SourceInitialized += (sender, args) => ApplyRoundedWindowRegion(window, 8);
            window.SizeChanged += (sender, args) => ApplyRoundedWindowRegion(window, 8);
            TryAttachToCorelOwner(window);
            _aiAssistantWindow = window;
            return window;
        }

        private void UpdateAiAssistantTheme()
        {
            if (_aiAssistantWindow == null)
            {
                return;
            }

            _aiAssistantWindow.Content = CreateAiAssistantContent(_aiAssistantWindow);
            ApplyRoundedWindowRegion(_aiAssistantWindow, 8);
        }

        private void UpdateBrandPanelTheme()
        {
            if (_brandPanelWindow == null)
            {
                return;
            }

            _brandPanelWindow.Content = CreateBrandPanelWindowContent(_brandPanelWindow);
            ApplyRoundedWindowRegion(_brandPanelWindow, 8);
            ApplyBrandPopupTheme();
        }

        private Border CreateAiAssistantContent(Window owner)
        {
            var palette = AiAssistantPalette.Create(_isLightTheme);
            var root = new Border
            {
                Background = new SolidColorBrush(palette.Panel),
                BorderBrush = new SolidColorBrush(palette.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true
            };

            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });

            var header = CreateAiAssistantHeader(owner, palette);
            Grid.SetRow(header, 0);
            layout.Children.Add(header);

            var body = CreateAiAssistantBody(palette);
            Grid.SetRow(body, 1);
            layout.Children.Add(body);

            var input = CreateAiAssistantInput(palette);
            Grid.SetRow(input, 2);
            layout.Children.Add(input);

            root.Child = layout;
            return root;
        }

        private Grid CreateAiAssistantHeader(Window owner, AiAssistantPalette palette)
        {
            var header = new Grid
            {
                Background = new SolidColorBrush(palette.Header),
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.MouseLeftButtonDown += (sender, args) =>
            {
                if (args.ButtonState != MouseButtonState.Pressed)
                {
                    return;
                }

                try
                {
                    owner.DragMove();
                }
                catch (InvalidOperationException)
                {
                }
            };

            var icon = new TextBlock
            {
                Text = "✦",
                FontSize = 13,
                Foreground = new SolidColorBrush(palette.Text),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 8, 0)
            };
            Grid.SetColumn(icon, 0);
            header.Children.Add(icon);

            var title = new TextBlock
            {
                Text = "AI 助手",
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(palette.Text),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(title, 1);
            header.Children.Add(title);

            var close = CreateAiAssistantIconButton("×", palette);
            close.Click += (sender, args) => owner.Hide();
            Grid.SetColumn(close, 2);
            header.Children.Add(close);

            return header;
        }

        private ScrollViewer CreateAiAssistantBody(AiAssistantPalette palette)
        {
            var stack = new StackPanel
            {
                Margin = new Thickness(16),
                Orientation = Orientation.Vertical
            };
            stack.Children.Add(CreateChatRow("AI", "你好！我是 Moyu.Cdr 助手，可以帮你：\n• 分析配色、推荐方案\n• 智能排版、一键出稿\n• 检查印刷问题\n• 批量处理文件", false, palette));
            stack.Children.Add(CreateChatRow("U", "帮我使用智能排版", true, palette));
            stack.Children.Add(CreateChatRow("AI", "好的！请选择排版模板类型，或直接粘贴文字内容，我来帮你智能排版。", false, palette));

            return new ScrollViewer
            {
                Content = stack,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Background = new SolidColorBrush(palette.Panel)
            };
        }

        private Border CreateAiAssistantInput(AiAssistantPalette palette)
        {
            var border = new Border
            {
                BorderBrush = new SolidColorBrush(palette.Border),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 12, 16, 12),
                Background = new SolidColorBrush(palette.Panel)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });

            var input = new TextBox
            {
                Text = "描述你想要的效果...",
                Height = 38,
                Padding = new Thickness(12, 0, 12, 0),
                BorderBrush = new SolidColorBrush(palette.Accent),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(palette.Elevated),
                Foreground = new SolidColorBrush(palette.Tertiary),
                FontWeight = FontWeights.Normal,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(input, 0);
            grid.Children.Add(input);

            var send = new Button
            {
                Content = "➤",
                Width = 40,
                Height = 38,
                Foreground = new SolidColorBrush(Color.FromRgb(20, 34, 4)),
                Background = new SolidColorBrush(palette.Accent),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FontSize = 13,
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            Grid.SetColumn(send, 2);
            grid.Children.Add(send);

            border.Child = grid;
            return border;
        }

        private Grid CreateChatRow(string avatarText, string message, bool user, AiAssistantPalette palette)
        {
            var row = new Grid
            {
                Margin = new Thickness(0, 0, 0, 14)
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var avatar = CreateChatAvatar(avatarText, palette);
            var bubble = new Border
            {
                MaxWidth = 240,
                Padding = new Thickness(12, 10, 12, 10),
                Background = new SolidColorBrush(user ? palette.UserBubble : palette.Elevated),
                BorderBrush = new SolidColorBrush(user ? palette.Accent : palette.Elevated),
                BorderThickness = user ? new Thickness(1) : new Thickness(0),
                CornerRadius = new CornerRadius(8)
            };
            bubble.Child = new TextBlock
            {
                Text = message,
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                LineHeight = 22,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(user ? palette.Text : palette.Secondary)
            };

            if (user)
            {
                Grid.SetColumn(bubble, 1);
                bubble.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(avatar, 2);
            }
            else
            {
                Grid.SetColumn(avatar, 0);
                Grid.SetColumn(bubble, 1);
                bubble.HorizontalAlignment = HorizontalAlignment.Left;
            }

            row.Children.Add(avatar);
            row.Children.Add(bubble);
            return row;
        }

        private Border CreateChatAvatar(string text, AiAssistantPalette palette)
        {
            var avatar = new Border
            {
                Width = 26,
                Height = 26,
                Margin = new Thickness(0, 0, 10, 0),
                Background = new SolidColorBrush(palette.Accent),
                CornerRadius = new CornerRadius(13),
                VerticalAlignment = VerticalAlignment.Top
            };
            avatar.Child = new TextBlock
            {
                Text = text,
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(20, 34, 4)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            return avatar;
        }

        private Button CreateAiAssistantIconButton(string text, AiAssistantPalette palette)
        {
            var button = new Button
            {
                Content = text,
                Width = 40,
                Height = 32,
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(palette.Tertiary),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            button.Template = CreatePlainButtonTemplate();
            return button;
        }

        private static ControlTemplate CreatePlainButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        private Grid CreateDockContent(out Button brandButton, out Button launcherButton, out Button aiButton, out Button closeButton, out Button dockLockButton, out Button dockExpandButton, out Button openDocumentFolderButton)
        {
            var root = new Grid
            {
                Width = GetDockWidth(),
                Height = GetDockHeight(),
                Background = Brushes.Transparent
            };
            _dockRoot = root;
            root.PreviewMouseLeftButtonDown += OnDockPreviewMouseLeftButtonDown;
            root.PreviewMouseMove += OnDockPreviewMouseMove;
            root.PreviewMouseLeftButtonUp += OnDockPreviewMouseLeftButtonUp;
            root.MouseEnter += OnDockMouseEnter;
            root.MouseLeave += OnDockMouseLeave;

            var border = new Border
            {
                Height = DockFrameThickness,
                Margin = new Thickness(0, 4, 0, 4),
                Padding = new Thickness(6, 3, 6, 3),
                Background = new SolidColorBrush(Color.FromRgb(30, 30, 30)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(13, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(DockCornerRadius),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _dockFrame = border;

            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _dockStack = stack;

            brandButton = CreateDockButton("墨鱼 for CDR", DockIconKind.Brand);
            stack.Children.Add(brandButton);
            AddSeparator(stack);
            launcherButton = CreateDockButton("启动台", DockIconKind.Launcher);
            stack.Children.Add(launcherButton);

            // 工作台入口：点一次打开 Fluent 单栏面板，和 moyu.CDR 一样"一个图标对应一个面板"。
            var workspaceButton = CreateDockButton("工作台", DockIconKind.Workspace);
            workspaceButton.Click += (sender, args) =>
            {
                // 先记一笔：点没点到和点到了但建窗口失败，是两种完全不同的故障。
                FluentWorkspaceWindow.LogMarker("dock-click");
                FluentWorkspaceWindow.ShowOrActivate();
            };
            stack.Children.Add(workspaceButton);
            aiButton = CreateDockButton("AI工作台", DockIconKind.Ai);
            stack.Children.Add(aiButton);
            AddSeparator(stack);
            _launcherPinnedHost = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(_launcherPinnedHost);
            AddSeparator(stack);
            _launcherRecentDockHost = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(_launcherRecentDockHost);
            AddSeparator(stack);
            openDocumentFolderButton = CreateDockButton("打开文档目录", DockIconKind.OpenDocumentFolder);
            stack.Children.Add(openDocumentFolderButton);
            dockLockButton = CreateDockButton("锁定工具条移动", DockIconKind.Unlock);
            dockExpandButton = CreateDockButton("收起工具条", DockIconKind.Collapse);
            closeButton = CreateDockButton("关闭", DockIconKind.Close);

            border.Child = stack;
            root.Children.Add(border);
            ApplyDockOrientation(root, border, stack);
            return root;
        }

        private Button CreateDockButton(string tooltip, DockIconKind iconKind)
        {
            return new Button
            {
                Width = IsCompactDockButton(iconKind) ? DockButtonSize : GetDockButtonWidth(),
                Height = DockButtonSize,
                Padding = new Thickness(0),
                Margin = new Thickness(0),
                Content = CreateDockButtonContent(iconKind, tooltip, GetDockButtonIconColor(iconKind)),
                Tag = iconKind,
                ToolTip = tooltip,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow
            };
        }

        private void AddSeparator(Panel stack)
        {
            var separator = new Border
            {
                Width = 1,
                Height = 18,
                Margin = new Thickness(5, 6, 5, 6),
                Background = new SolidColorBrush(Color.FromRgb(54, 54, 58))
            };
            _dockSeparators.Add(separator);
            stack.Children.Add(separator);
        }

        private void ApplyDockOrientation(Grid root, Border border, StackPanel stack)
        {
            var vertical = false;
            root.Width = GetDockWidth();
            root.Height = GetDockHeight();
            border.Width = vertical ? GetDockFrameWidth() : double.NaN;
            border.Height = vertical ? double.NaN : DockFrameThickness;
            border.Margin = vertical ? new Thickness(4, 0, 4, 0) : new Thickness(0, DockFrameOuterVerticalMargin, 0, DockFrameOuterVerticalMargin);
            border.Padding = vertical ? new Thickness(3, 6, 3, 6) : new Thickness(6, 3, 6, 3);
            stack.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
            stack.HorizontalAlignment = HorizontalAlignment.Center;
            stack.VerticalAlignment = VerticalAlignment.Center;

            foreach (UIElement child in stack.Children)
            {
                if (child is Button button)
                {
                    button.Width = button.Tag is DockIconKind iconKind && IsCompactDockButton(iconKind) ? DockButtonSize : GetDockButtonWidth();
                    button.Height = DockButtonSize;
                }

                if (child is StackPanel childStack)
                {
                    childStack.Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
                }
            }

            foreach (var separator in _dockSeparators)
            {
                separator.Width = vertical ? 18 : 1;
                separator.Height = vertical ? 1 : 18;
                separator.Margin = vertical ? new Thickness(6, 5, 6, 5) : new Thickness(5, 6, 5, 6);
            }

            ApplyDockExpandedVisibility();
        }

        private void ApplyDockExpandedVisibility()
        {
            if (_dockStack == null)
            {
                return;
            }

            var expanded = _dockDisplayMode == DockDisplayMode.IconText;
            for (var index = 0; index < _dockStack.Children.Count; index++)
            {
                var child = _dockStack.Children[index];
                var visible = expanded || IsDockCollapsedChildVisible(index, child);
                child.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private bool IsDockCollapsedChildVisible(int index, UIElement child)
        {
            if (child is Button button && button.Tag is DockIconKind iconKind)
            {
                // 折叠态是白名单：不在这里列出的按钮会被隐藏，新增入口必须同步登记。
                return iconKind == DockIconKind.Brand
                    || iconKind == DockIconKind.Launcher
                    || iconKind == DockIconKind.Workspace
                    || iconKind == DockIconKind.Ai
                    || iconKind == DockIconKind.OpenDocumentFolder;
            }

            if (child is Border separator && _dockSeparators.Contains(separator))
            {
                // 索引随按钮增减而变：1 = 品牌分隔线，9 = 打开文档目录前的分隔线。
                return index == 1 || index == 9;
            }

            return false;
        }

        private void SetDockOrientation(DockOrientation orientation)
        {
            orientation = DockOrientation.Horizontal;
            if (_dockOrientation == orientation)
            {
                return;
            }

            _dockOrientation = orientation;
            if (_dockRoot != null && _dockFrame != null && _dockStack != null)
            {
                ApplyDockOrientation(_dockRoot, _dockFrame, _dockStack);
            }

            _dockWindow.Width = GetDockWidth();
            _dockWindow.Height = GetDockHeight();
        }

        private void ApplyDockLayout()
        {
            var centerX = _dockWindow.Left + _dockWindow.Width / 2;
            var centerY = _dockWindow.Top + _dockWindow.Height / 2;
            var wasVisible = _dockWindow.IsVisible;
            if (_dockRoot != null && _dockFrame != null && _dockStack != null)
            {
                ApplyDockOrientation(_dockRoot, _dockFrame, _dockStack);
            }

            _dockWindow.Width = GetDockWidth();
            _dockWindow.Height = GetDockHeight();
            if (wasVisible)
            {
                MoveDockWindowKeepingEdge(centerX - _dockWindow.Width / 2, centerY - _dockWindow.Height / 2);
            }
        }

        private void MoveDockWindowKeepingEdge(double left, double top)
        {
            var hiddenToEdge = _dockHiddenToEdge;
            var edge = _dockAutoHideEdge;
            MoveDockWindow(left, top);
            _dockHiddenToEdge = hiddenToEdge;
            _dockAutoHideEdge = edge;
        }

        private void CloseDockFromNavigation()
        {
            if (_disposed)
            {
                return;
            }

            _uiMode = "dock";
            CloseBrandPopup();
            UpdateDockActiveState();
            Hide();
            _logger.Info("Addon split floating dock closed from navigation button.");
        }

        private async System.Threading.Tasks.Task OpenCurrentDocumentFolderAsync()
        {
            if (_disposed || !_openDocumentFolderButton.IsEnabled)
            {
                return;
            }

            _openDocumentFolderButton.IsEnabled = false;
            try
            {
                var response = await NativeToolCommandExecutor.ExecuteAsync(
                    Actions.BatchExportReadDocumentInfo,
                    new JObject(),
                    System.Threading.CancellationToken.None);

                if (!response.Success)
                {
                    ShowOpenDocumentFolderPrompt(ResolveOpenDocumentFolderFailureMessage(response.ErrorCode));
                    _logger.Warn("Open document folder failed while reading document info: " + response.ErrorCode + " " + response.Message);
                    return;
                }

                var directory = response.Payload.Value<string>("documentDirectory") ?? string.Empty;
                var documentName = response.Payload.Value<string>("documentName") ?? string.Empty;
                if (string.IsNullOrWhiteSpace(directory))
                {
                    ShowOpenDocumentFolderPrompt(string.IsNullOrWhiteSpace(documentName)
                        ? "当前没有打开文档"
                        : "当前文档还没有保存，无法打开文档目录");
                    _logger.Warn("Open document folder skipped because document directory is empty.");
                    return;
                }

                string normalizedDirectory;
                try
                {
                    normalizedDirectory = ExplorerFolderService.NormalizeFolderPath(directory);
                }
                catch (Exception ex)
                {
                    ShowOpenDocumentFolderPrompt("文档目录不存在或无法访问");
                    _logger.Warn("Open document folder skipped because directory path is invalid: " + ex.Message);
                    return;
                }

                if (!System.IO.Directory.Exists(normalizedDirectory))
                {
                    ShowOpenDocumentFolderPrompt("文档目录不存在或无法访问");
                    _logger.Warn("Open document folder skipped because directory does not exist: " + normalizedDirectory);
                    return;
                }

                try
                {
                    ExplorerFolderService.OpenOrActivate(normalizedDirectory);
                    _logger.Info("Open document folder completed: " + normalizedDirectory);
                }
                catch (Exception ex)
                {
                    ShowOpenDocumentFolderPrompt("打开文档目录失败");
                    _logger.Warn("Open document folder failed: " + ex.Message);
                }
            }
            catch (Exception ex)
            {
                ShowOpenDocumentFolderPrompt("打开文档目录失败");
                _logger.Warn("Open document folder command failed: " + ex.Message);
            }
            finally
            {
                _openDocumentFolderButton.IsEnabled = true;
            }
        }

        private static string ResolveOpenDocumentFolderFailureMessage(string? errorCode)
        {
            if (string.Equals(errorCode, ErrorCodes.NoDocument, StringComparison.Ordinal))
            {
                return "当前没有打开文档";
            }

            if (string.Equals(errorCode, ErrorCodes.StateForbidden, StringComparison.Ordinal))
            {
                return "插件正在启动或处理其他任务，请稍后再试";
            }

            if (string.Equals(errorCode, ErrorCodes.TaskCancelled, StringComparison.Ordinal))
            {
                return "操作已取消";
            }

            // 这两类错误原本会落到泛化的“打开文档目录失败”，把真正原因盖住；
            // 分开提示，用户才知道是服务未启动/配置缺失，而不是文档目录本身有问题。
            if (string.Equals(errorCode, ErrorCodes.CloudUnavailable, StringComparison.Ordinal))
            {
                return "联网授权校验失败，请检查本地授权服务是否已启动";
            }

            if (string.Equals(errorCode, ErrorCodes.CloudNotConfigured, StringComparison.Ordinal))
            {
                return "云授权客户端未配置";
            }

            return "打开文档目录失败";
        }

        private void ShowOpenDocumentFolderPrompt(string message)
        {
            NativePanelResourceLoader.SetTheme(_isLightTheme ? NativePanelThemeMode.Light : NativePanelThemeMode.Dark);
            NativePromptDialog.Show(_dockWindow, "打开文档目录", message, NativePromptKind.Warning);
        }

        private void EnsureWebPanelAttached()
        {
            if (_webView2Manager == null)
            {
                _panel.ShowFallback();
                return;
            }

            _panel.ShowWebView();
        }

        private void ShowPanelWindow()
        {
            CancelPendingPanelReveal();
            _panelWindow.Opacity = 1;
            PositionPanelWindow();
            if (!_panelWindow.IsVisible)
            {
                _panelWindow.Show();
            }

            KeepAboveCorel(_panelWindow);
        }

        private void ShowPanelWindowAfterNavigation()
        {
            CancelPendingPanelReveal();
            _panelWindow.Opacity = 0;
            PositionPanelWindow();
            if (!_panelWindow.IsVisible)
            {
                _panelWindow.Show();
            }

            KeepAboveCorel(_panelWindow);

            if (_webView2Manager == null)
            {
                RevealPanelWindow("no WebView2 manager");
                return;
            }

            _pendingPanelNavigationCompletedHandler = (sender, args) =>
            {
                _logger.Info("Addon split floating panel navigation completed; waiting for web ui ready.");
            };
            _webView2Manager.NavigationCompleted += _pendingPanelNavigationCompletedHandler;

            _pendingPanelRevealTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(2600)
            };
            _pendingPanelRevealTimer.Tick += OnPendingPanelRevealTimerTick;
            _pendingPanelRevealTimer.Start();
        }

        private void OnPendingPanelRevealTimerTick(object? sender, EventArgs e)
        {
            RevealPanelWindow("navigation reveal timeout");
        }

        private void RevealPanelWindow(string reason)
        {
            CancelPendingPanelReveal();
            _panelWindow.Opacity = 1;
            KeepAboveCorel(_panelWindow);
            _logger.Info("Addon split floating panel revealed: " + reason);
        }

        private void CancelPendingPanelReveal()
        {
            if (_pendingPanelRevealTimer != null)
            {
                _pendingPanelRevealTimer.Stop();
                _pendingPanelRevealTimer.Tick -= OnPendingPanelRevealTimerTick;
                _pendingPanelRevealTimer = null;
            }

            if (_pendingPanelNavigationCompletedHandler != null && _webView2Manager != null)
            {
                _webView2Manager.NavigationCompleted -= _pendingPanelNavigationCompletedHandler;
                _pendingPanelNavigationCompletedHandler = null;
            }
        }

        private void HidePanelWindowAndReleaseWebView(string reason)
        {
            CancelPendingPanelReveal();
            _panelWindow.Opacity = 1;
            if (_panelWindow.IsVisible)
            {
                _panelWindow.Hide();
            }

            ScheduleHiddenWebViewRelease(reason);
        }

        private void ScheduleHiddenWebViewRelease(string reason)
        {
            CancelHiddenWebViewRelease();
            if (_webView2Manager == null || !_webView2Manager.HasLiveBrowser)
            {
                return;
            }

            _hiddenWebViewReleaseReason = reason;
            _hiddenWebViewReleaseTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(HiddenWebViewWarmRetentionMs)
            };
            _hiddenWebViewReleaseTimer.Tick += OnHiddenWebViewReleaseTimerTick;
            _hiddenWebViewReleaseTimer.Start();
            _logger.Info("Addon split floating panel WebView2 warm retention started: " + reason);
        }

        private void OnHiddenWebViewReleaseTimerTick(object? sender, EventArgs e)
        {
            var reason = string.IsNullOrWhiteSpace(_hiddenWebViewReleaseReason)
                ? "hidden panel warm retention elapsed"
                : _hiddenWebViewReleaseReason;
            CancelHiddenWebViewRelease();
            if (_panelWindow.IsVisible || string.Equals(_uiMode, "panel", StringComparison.Ordinal))
            {
                _logger.Info("Addon split floating panel WebView2 release skipped because panel is visible.");
                return;
            }

            _panel.ReleaseWebViewForHiddenPanel(reason);
            _logger.Info("Addon split floating panel WebView2 released after warm retention: " + reason);
        }

        private void CancelHiddenWebViewRelease()
        {
            if (_hiddenWebViewReleaseTimer == null)
            {
                return;
            }

            _hiddenWebViewReleaseTimer.Stop();
            _hiddenWebViewReleaseTimer.Tick -= OnHiddenWebViewReleaseTimerTick;
            _hiddenWebViewReleaseTimer = null;
            _hiddenWebViewReleaseReason = string.Empty;
        }

        private void UpdateDockActiveState()
        {
            SetButtonActive(_brandButton, _brandPopup?.IsOpen == true);
            SetButtonActive(_launcherButton, _launcherWindow?.IsVisible == true);
            SetButtonActive(_aiButton, _aiAssistantWindow?.IsVisible == true);
            SetButtonActive(_openDocumentFolderButton, false);
            SetButtonActive(_dockLockButton, false);
            SetButtonActive(_dockExpandButton, false);
            SetButtonActive(_closeButton, false);
            RefreshToolbarQuickButtons();
        }

        private void UpdateDockTheme()
        {
            if (_dockFrame != null)
            {
                _dockFrame.Background = new SolidColorBrush(DockPalette.FrameBackground(_isLightTheme));
                _dockFrame.BorderBrush = new SolidColorBrush(DockPalette.FrameBorder(_isLightTheme));
            }

            foreach (var separator in _dockSeparators)
            {
                separator.Background = new SolidColorBrush(DockPalette.Separator(_isLightTheme));
            }

            ApplyBrandPopupTheme();
            RefreshLauncherPinnedDockButtons();
            RefreshLauncherRecentDockButtons();
            UpdateLauncherTheme();
            RefreshToolbarQuickButtons();
        }

        private void UpdateLauncherTheme()
        {
            if (_launcherWindow == null)
            {
                return;
            }

            _launcherWindow.Content = CreateLauncherContent();
            RefreshLauncherContent();
            ApplyRoundedWindowRegion(_launcherWindow, 8);
        }

        private void SetButtonActive(Button button, bool active)
        {
            button.Template = CreateDockButtonTemplate(active);
            button.Background = Brushes.Transparent;

            if (button.Tag is DockIconKind iconKind)
            {
                button.Content = CreateDockButtonContent(
                    iconKind,
                    Convert.ToString(button.ToolTip) ?? string.Empty,
                    GetDockButtonIconColor(iconKind));
            }
        }

        private Color GetDockButtonIconColor(DockIconKind iconKind)
        {
            return iconKind == DockIconKind.Brand
                ? DockPalette.ActiveIcon
                : DockPalette.IconColor(_isLightTheme);
        }

        private void ToggleBrandPopup()
        {
            if (_brandPopup == null)
            {
                _brandPopup = CreateBrandPopup();
            }

            ApplyBrandPopupPlacement();
            _brandPopup.IsOpen = !_brandPopup.IsOpen;
            UpdateDockActiveState();
            if (_brandPopup.IsOpen)
            {
                _logger.Info("Addon split floating dock brand menu opened.");
            }
        }

        private void CloseBrandPopup()
        {
            if (_brandPopup != null)
            {
                _brandPopup.IsOpen = false;
            }
        }

        private void ToggleLauncherPanel()
        {
            CloseBrandPopup();
            if (_launcherWindow != null && _launcherWindow.IsVisible)
            {
                _launcherWindow.Hide();
                UpdateDockActiveState();
                return;
            }

            if (_launcherWindow == null)
            {
                _launcherWindow = CreateLauncherWindow();
            }

            RefreshLauncherContent();
            ApplyLauncherWindowHeight();
            PositionLauncherWindow();
            _launcherWindow.Show();
            _launcherWindow.Activate();
            KeepAboveCorel(_launcherWindow);
            UpdateDockActiveState();
            _logger.Info("Addon launcher panel opened.");
        }

        private void OnDockSourceInitialized(object? sender, EventArgs e)
        {
            var handle = new WindowInteropHelper(_dockWindow).Handle;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            _dockHwndSource = HwndSource.FromHwnd(handle);
            _dockHwndSource?.AddHook(OnDockWindowMessage);
            RegisterLauncherHotKey(handle);
        }

        private IntPtr OnDockWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WindowsMessageHotKey && wParam.ToInt32() == LauncherHotKeyId)
            {
                ToggleLauncherPanel();
                handled = true;
            }

            return IntPtr.Zero;
        }

        private void RegisterLauncherHotKey(IntPtr handle)
        {
            if (_launcherHotKeyRegistered || handle == IntPtr.Zero)
            {
                return;
            }

            _launcherHotKeyRegistered = RegisterHotKey(handle, LauncherHotKeyId, GetLauncherHotKeyModifiers(), GetLauncherHotKeyVirtualKey());
            if (!_launcherHotKeyRegistered)
            {
                _logger.Warn("Launcher hotkey registration failed: " + GetLauncherHotKeyDisplayText() + ".");
            }
        }

        private void ResetLauncherHotKeyRegistration()
        {
            var handle = new WindowInteropHelper(_dockWindow).Handle;
            if (_launcherHotKeyRegistered && handle != IntPtr.Zero)
            {
                UnregisterHotKey(handle, LauncherHotKeyId);
                _launcherHotKeyRegistered = false;
            }

            RegisterLauncherHotKey(handle);
        }

        private uint GetLauncherHotKeyModifiers()
        {
            if (string.Equals(_config.Launcher.HotkeyModifiers, "Ctrl", StringComparison.OrdinalIgnoreCase))
            {
                return HotKeyModifierControl;
            }

            if (string.Equals(_config.Launcher.HotkeyModifiers, "CtrlAlt", StringComparison.OrdinalIgnoreCase))
            {
                return HotKeyModifierControl | HotKeyModifierAlt;
            }

            return HotKeyModifierAlt;
        }

        private uint GetLauncherHotKeyVirtualKey()
        {
            return string.Equals(_config.Launcher.HotkeyKey, "L", StringComparison.OrdinalIgnoreCase)
                ? VirtualKeyL
                : VirtualKeySpace;
        }

        private string GetLauncherHotKeyDisplayText()
        {
            var modifier = string.Equals(_config.Launcher.HotkeyModifiers, "CtrlAlt", StringComparison.OrdinalIgnoreCase)
                ? "Ctrl + Alt"
                : string.Equals(_config.Launcher.HotkeyModifiers, "Ctrl", StringComparison.OrdinalIgnoreCase)
                    ? "Ctrl"
                    : "Alt";
            return modifier + " + " + (string.Equals(_config.Launcher.HotkeyKey, "L", StringComparison.OrdinalIgnoreCase) ? "L" : "Space");
        }

        private void UnregisterLauncherHotKey()
        {
            if (_launcherHotKeyRegistered)
            {
                var handle = new WindowInteropHelper(_dockWindow).Handle;
                if (handle != IntPtr.Zero)
                {
                    UnregisterHotKey(handle, LauncherHotKeyId);
                }

                _launcherHotKeyRegistered = false;
            }

            if (_dockHwndSource != null)
            {
                _dockHwndSource.RemoveHook(OnDockWindowMessage);
                _dockHwndSource = null;
            }
        }

        private Window CreateLauncherWindow()
        {
            var window = new Window
            {
                Width = LauncherPanelWidth,
                Height = LauncherPanelHeight,
                MinWidth = LauncherPanelWidth,
                MinHeight = LauncherPanelHeight,
                MaxHeight = LauncherPanelMaxHeight,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = false,
                ShowInTaskbar = false,
                Content = CreateLauncherContent()
            };
            window.Closing += OnLauncherClosing;
            window.Deactivated += OnLauncherDeactivated;
            window.SourceInitialized += (sender, args) => ApplyRoundedWindowRegion(window, 8);
            window.SizeChanged += (sender, args) => ApplyRoundedWindowRegion(window, 8);
            TryAttachToCorelOwner(window);
            return window;
        }

        private Border CreateLauncherContent()
        {
            var frame = new Border
            {
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true,
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 22,
                    ShadowDepth = 8,
                    Opacity = 0.18,
                    Color = Colors.Black
                }
            };

            var grid = new Grid
            {
                Margin = new Thickness(12, 10, 12, 10)
            };
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(48) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            grid.Children.Add(CreateLauncherSearchHeader());

            var scroll = CreateLauncherScrollViewer(new Thickness(0, 2, 0, 0));
            _launcherContentHost = new StackPanel();
            _launcherSideHost = null;
            _launcherAllPanel = null;
            scroll.Content = _launcherContentHost;
            Grid.SetRow(scroll, 1);
            grid.Children.Add(scroll);
            frame.Child = grid;
            return frame;
        }

        private UIElement CreateLauncherSearchHeader()
        {
            var grid = new Grid
            {
                Margin = new Thickness(0)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var searchFrame = new Border
            {
                Height = 42,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var searchGrid = new Grid();
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var icon = CreateBrandMenuIcon(BrandMenuIconKind.Search, DockPalette.MenuIcon(_isLightTheme));
            icon.Width = 16;
            icon.Height = 16;
            icon.Margin = new Thickness(2, 0, 8, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            searchGrid.Children.Add(icon);

            _launcherSearchBox = new TextBox
            {
                Height = 42,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                FontSize = 16,
                Text = string.Empty,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            _launcherSearchBox.Template = CreateLauncherSearchTextBoxTemplate("搜索", 16);
            _launcherSearchBox.TextChanged += (sender, args) => RefreshLauncherContent();
            Grid.SetColumn(_launcherSearchBox, 1);
            searchGrid.Children.Add(_launcherSearchBox);
            searchFrame.Child = searchGrid;
            grid.Children.Add(searchFrame);

            var avatar = CreateLauncherAvatar();
            Grid.SetColumn(avatar, 1);
            grid.Children.Add(avatar);
            return grid;
        }

        private void RefreshLauncherContent()
        {
            if (_launcherContentHost == null)
            {
                return;
            }

            _launcherContentHost.Children.Clear();
            var query = _launcherSearchBox?.Text == null ? string.Empty : _launcherSearchBox.Text.Trim();

            _launcherRecentPanel = CreateLauncherQuickPanel();
            var recentVisible = 0;
            foreach (var key in _config.Launcher.RecentToolKeys)
            {
                var tool = FindLauncherTool(key);
                if (tool != null && !IsLauncherToolRemoved(tool.Key) && LauncherToolMatches(tool, query))
                {
                    if (_config.Launcher.RecentExpanded || recentVisible < 6)
                    {
                        _launcherRecentPanel.Children.Add(CreateLauncherShelfToolButton(tool, LauncherToolMenuScope.Recent));
                    }

                    recentVisible++;
                }
            }
            AddLauncherShelfSection(
                "最近使用",
                _launcherRecentPanel,
                recentVisible == 0 ? "暂无使用记录" : string.Empty,
                recentVisible > 6 ? CreateLauncherRecentToggleButton(recentVisible) : null);

            _launcherPinnedPanel = CreateLauncherQuickPanel();
            var fixedVisible = 0;
            foreach (var key in _config.Launcher.FavoriteToolKeys)
            {
                var tool = FindLauncherTool(key);
                if (tool != null && !IsLauncherToolRemoved(tool.Key) && LauncherToolMatches(tool, query))
                {
                    if (fixedVisible < 6)
                    {
                        _launcherPinnedPanel.Children.Add(CreateLauncherShelfToolButton(tool, LauncherToolMenuScope.Fixed));
                    }

                    fixedVisible++;
                }
            }
            AddLauncherShelfSection("已固定", _launcherPinnedPanel, fixedVisible == 0 ? "暂无固定功能" : string.Empty, CreateLauncherShelfTextButton("全部 >", null));

            _launcherFavoritePanel = CreateLauncherQuickPanel();
            var marketVisible = 0;
            foreach (var tool in GetOrderedLauncherTools())
            {
                if (!IsLauncherToolRemoved(tool.Key) && LauncherToolMatches(tool, query))
                {
                    if (marketVisible < 6)
                    {
                        _launcherFavoritePanel.Children.Add(CreateLauncherShelfToolButton(tool, LauncherToolMenuScope.Market));
                    }

                    marketVisible++;
                }
            }
            AddLauncherShelfSection("市场精选", _launcherFavoritePanel, marketVisible == 0 ? "暂无匹配功能" : string.Empty, null);
        }

        private Border CreateLauncherPanelCard()
        {
            return new Border
            {
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0)
            };
        }

        private Border CreateLauncherAvatar()
        {
            var name = System.Environment.UserName;
            var initial = string.IsNullOrWhiteSpace(name) ? "企" : name.Substring(0, 1).ToUpperInvariant();
            return new Border
            {
                Width = 34,
                Height = 34,
                Margin = new Thickness(10, 0, 0, 0),
                CornerRadius = new CornerRadius(17),
                Background = new SolidColorBrush(DockPalette.ActiveBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(77, 7, 193, 96)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = initial,
                    FontSize = 13,
                    Foreground = new SolidColorBrush(DockPalette.ActiveIcon),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        private ControlTemplate CreateLauncherSearchTextBoxTemplate(string placeholder, double fontSize)
        {
            var template = new ControlTemplate(typeof(TextBox));
            var grid = new FrameworkElementFactory(typeof(Grid));

            var presenter = new FrameworkElementFactory(typeof(ScrollViewer));
            presenter.Name = "PART_ContentHost";
            presenter.SetValue(FrameworkElement.MarginProperty, new Thickness(0));
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            grid.AppendChild(presenter);

            var hint = new FrameworkElementFactory(typeof(TextBlock));
            hint.Name = "LauncherSearchPlaceholder";
            hint.SetValue(TextBlock.TextProperty, placeholder);
            hint.SetValue(TextBlock.FontSizeProperty, fontSize);
            hint.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)));
            hint.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            hint.SetValue(UIElement.IsHitTestVisibleProperty, false);
            hint.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            grid.AppendChild(hint);

            template.VisualTree = grid;

            var hasText = new Trigger { Property = TextBox.TextProperty, Value = string.Empty };
            hasText.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "LauncherSearchPlaceholder"));
            template.Triggers.Add(hasText);

            var focused = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focused.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, "LauncherSearchPlaceholder"));
            template.Triggers.Add(focused);

            var defaultState = new Trigger { Property = TextBox.TextProperty, Value = null };
            defaultState.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "LauncherSearchPlaceholder"));
            template.Triggers.Add(defaultState);
            return template;
        }

        private bool LauncherToolMatches(LauncherTool tool, string query)
        {
            return string.IsNullOrWhiteSpace(query)
                || tool.Title.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0
                || tool.Key.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void AddLauncherShelfSection(string title, WrapPanel content, string emptyText, UIElement? action)
        {
            if (_launcherContentHost == null)
            {
                return;
            }

            var card = CreateLauncherPanelCard();
            card.Margin = new Thickness(0, 0, 0, 12);
            card.Padding = new Thickness(0);

            var stack = new StackPanel();
            stack.Children.Add(CreateLauncherShelfHeader(title, action));
            if (content.Children.Count == 0 && !string.IsNullOrWhiteSpace(emptyText))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = emptyText,
                    FontSize = 12,
                    Margin = new Thickness(0, 8, 0, 2),
                    Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme))
                });
            }
            else
            {
                stack.Children.Add(content);
            }

            card.Child = stack;
            _launcherContentHost.Children.Add(card);
        }

        private UIElement CreateLauncherShelfHeader(string title, UIElement? action)
        {
            var grid = new Grid
            {
                Margin = new Thickness(0, 0, 0, 6)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            grid.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            });

            if (action != null)
            {
                Grid.SetColumn(action, 2);
                grid.Children.Add(action);
            }

            return grid;
        }

        private Button CreateLauncherRecentToggleButton(int count)
        {
            var expanded = _config.Launcher.RecentExpanded;
            var button = CreateLauncherShelfTextButton(expanded ? "收起" : "展开 (" + count.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")", null);
            button.Click += (sender, args) =>
            {
                _config.Launcher.RecentExpanded = !_config.Launcher.RecentExpanded;
                SaveConfig();
                ApplyLauncherWindowHeight();
                RefreshLauncherContent();
                PositionLauncherWindow();
            };
            return button;
        }

        private Button CreateLauncherShelfTextButton(string text, Action? action)
        {
            var button = new Button
            {
                Height = 24,
                MinWidth = 44,
                Padding = new Thickness(6, 0, 6, 0),
                Content = text,
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreatePillButtonTemplate(4);
            if (action != null)
            {
                button.Click += (sender, args) => action();
            }

            return button;
        }

        private void ApplyLauncherWindowHeight()
        {
            if (_launcherWindow == null)
            {
                return;
            }

            _launcherWindow.Height = _config.Launcher.RecentExpanded ? LauncherPanelMaxHeight : LauncherPanelHeight;
        }

        private UIElement CreateLauncherSectionTitle(string title)
        {
            var grid = new Grid
            {
                Margin = new Thickness(0, 0, 0, 2)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            grid.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            });

            var line = new Border
            {
                Height = 1,
                Margin = new Thickness(10, 0, 0, 0),
                Background = new SolidColorBrush(DockPalette.Separator(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(line, 1);
            grid.Children.Add(line);
            return grid;
        }

        private Button CreateLauncherHeaderButton(string text, Action action)
        {
            var button = new Button
            {
                Height = 28,
                MinWidth = 78,
                Padding = new Thickness(12, 0, 12, 0),
                Margin = new Thickness(8, 0, 10, 0),
                Content = text,
                FontSize = 13,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            button.Template = CreatePillButtonTemplate(4);
            button.Click += (sender, args) => action();
            return button;
        }

        private ScrollViewer CreateLauncherScrollViewer(Thickness padding)
        {
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = padding
            };

            scroll.Resources.Add(typeof(ScrollBar), CreateLauncherScrollBarStyle());
            var hideTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(760)
            };
            hideTimer.Tick += (sender, args) =>
            {
                hideTimer.Stop();
                SetLauncherScrollBarsOpacity(scroll, 0);
            };

            void ShowTransientScrollBar()
            {
                SetLauncherScrollBarsOpacity(scroll, 1);
                hideTimer.Stop();
                hideTimer.Start();
            }

            scroll.Loaded += (sender, args) => SetLauncherScrollBarsOpacity(scroll, 0);
            scroll.ScrollChanged += (sender, args) => ShowTransientScrollBar();
            scroll.PreviewMouseWheel += (sender, args) => ShowTransientScrollBar();
            return scroll;
        }

        private Style CreateLauncherScrollBarStyle()
        {
            var thumb = ColorToHex(_isLightTheme ? Color.FromArgb(102, 0, 0, 0) : Color.FromArgb(102, 255, 255, 255));
            var hover = ColorToHex(_isLightTheme ? Color.FromArgb(140, 0, 0, 0) : Color.FromArgb(140, 255, 255, 255));
            var xaml =
                "<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" " +
                "xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" " +
                "TargetType=\"{x:Type ScrollBar}\">" +
                "<Setter Property=\"Width\" Value=\"6\"/>" +
                "<Setter Property=\"MinWidth\" Value=\"6\"/>" +
                "<Setter Property=\"Opacity\" Value=\"0\"/>" +
                "<Setter Property=\"Background\" Value=\"Transparent\"/>" +
                "<Setter Property=\"Template\"><Setter.Value>" +
                "<ControlTemplate TargetType=\"{x:Type ScrollBar}\">" +
                "<Grid x:Name=\"Root\" Width=\"6\" Background=\"Transparent\">" +
                "<Track x:Name=\"PART_Track\" IsDirectionReversed=\"True\">" +
                "<Track.DecreaseRepeatButton><RepeatButton Opacity=\"0\" Focusable=\"False\" Command=\"{x:Static ScrollBar.PageUpCommand}\"/></Track.DecreaseRepeatButton>" +
                "<Track.IncreaseRepeatButton><RepeatButton Opacity=\"0\" Focusable=\"False\" Command=\"{x:Static ScrollBar.PageDownCommand}\"/></Track.IncreaseRepeatButton>" +
                "<Track.Thumb><Thumb x:Name=\"Thumb\" Background=\"" + thumb + "\">" +
                "<Thumb.Template><ControlTemplate TargetType=\"{x:Type Thumb}\">" +
                "<Border CornerRadius=\"3\" Background=\"{TemplateBinding Background}\"/>" +
                "</ControlTemplate></Thumb.Template>" +
                "</Thumb></Track.Thumb>" +
                "</Track></Grid>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property=\"Orientation\" Value=\"Horizontal\"><Setter TargetName=\"Root\" Property=\"Height\" Value=\"6\"/><Setter TargetName=\"Root\" Property=\"Width\" Value=\"Auto\"/></Trigger>" +
                "<Trigger SourceName=\"Thumb\" Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"Thumb\" Property=\"Background\" Value=\"" + hover + "\"/></Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate>" +
                "</Setter.Value></Setter>" +
                "</Style>";

            return (Style)XamlReader.Parse(xaml);
        }

        private static string ColorToHex(Color color)
        {
            return "#" + color.A.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)
                + color.R.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)
                + color.G.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)
                + color.B.ToString("X2", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static void SetLauncherScrollBarsOpacity(DependencyObject root, double opacity)
        {
            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var index = 0; index < count; index++)
            {
                var child = VisualTreeHelper.GetChild(root, index);
                if (child is ScrollBar scrollBar)
                {
                    scrollBar.Opacity = opacity;
                }

                SetLauncherScrollBarsOpacity(child, opacity);
            }
        }

        private WrapPanel CreateLauncherQuickPanel()
        {
            return new WrapPanel
            {
                Margin = new Thickness(0)
            };
        }

        private void AddLauncherSideSection(string title, Panel content, string emptyText)
        {
            if (_launcherSideHost == null)
            {
                return;
            }

            var card = CreateLauncherPanelCard();
            card.Margin = new Thickness(0, 0, 0, 12);
            var stack = new StackPanel();
            stack.Children.Add(CreateLauncherSectionTitle(title));
            if (content.Children.Count == 0 && !string.IsNullOrWhiteSpace(emptyText))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = emptyText,
                    FontSize = 12,
                    Margin = new Thickness(0, 8, 0, 0),
                    Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme))
                });
            }
            else
            {
                stack.Children.Add(content);
            }

            card.Child = stack;
            _launcherSideHost.Children.Add(card);
        }

        private UIElement CreateLauncherCompactGroupCard(string group, WrapPanel tools)
        {
            var card = new Border
            {
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(8),
                Background = new SolidColorBrush(DockPalette.ToolbarQuickButtonBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                AllowDrop = true
            };
            card.Drop += (sender, args) =>
            {
                var sourceKey = Convert.ToString(args.Data.GetData(typeof(string)));
                if (!string.IsNullOrWhiteSpace(sourceKey))
                {
                    AddLauncherToolToGroup(sourceKey, group);
                }
            };

            var stack = new StackPanel();
            var header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleHost = new Grid();
            var title = new TextBlock
            {
                Text = group,
                FontSize = 13,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.IBeam
            };
            var titleInput = new TextBox
            {
                Text = group,
                Height = 24,
                Padding = new Thickness(6, 0, 6, 0),
                FontSize = 13,
                Visibility = Visibility.Collapsed,
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(DockPalette.ActiveIcon),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            titleHost.Children.Add(title);
            titleHost.Children.Add(titleInput);

            var renameCommitted = false;
            void EndInlineRename(bool commit)
            {
                if (renameCommitted)
                {
                    return;
                }

                if (!commit)
                {
                    titleInput.Text = group;
                    titleInput.Visibility = Visibility.Collapsed;
                    title.Visibility = Visibility.Visible;
                    return;
                }

                renameCommitted = true;
                var name = titleInput.Text == null ? string.Empty : titleInput.Text.Trim();
                if (string.IsNullOrWhiteSpace(name) || string.Equals(name, group, StringComparison.Ordinal))
                {
                    titleInput.Text = group;
                    titleInput.Visibility = Visibility.Collapsed;
                    title.Visibility = Visibility.Visible;
                    renameCommitted = false;
                    return;
                }

                ApplyLauncherGroupRename(group, name);
            }

            void StartInlineRename()
            {
                renameCommitted = false;
                titleInput.Text = group;
                title.Visibility = Visibility.Collapsed;
                titleInput.Visibility = Visibility.Visible;
                titleInput.Dispatcher.BeginInvoke(new Action(() =>
                {
                    titleInput.Focus();
                    titleInput.SelectAll();
                }), System.Windows.Threading.DispatcherPriority.Input);
            }

            title.MouseLeftButtonDown += (sender, args) =>
            {
                if (args.ClickCount >= 2)
                {
                    StartInlineRename();
                    args.Handled = true;
                }
            };
            titleInput.KeyDown += (sender, args) =>
            {
                if (args.Key == Key.Enter)
                {
                    EndInlineRename(commit: true);
                    args.Handled = true;
                }
                else if (args.Key == Key.Escape)
                {
                    EndInlineRename(commit: false);
                    args.Handled = true;
                }
            };
            titleInput.LostKeyboardFocus += (sender, args) => EndInlineRename(commit: true);
            header.Children.Add(titleHost);

            var groupActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(8, 0, 0, 0)
            };
            groupActions.Children.Add(CreateLauncherGroupActionButton(BrandMenuIconKind.Edit, "重命名分组", StartInlineRename));
            groupActions.Children.Add(CreateLauncherGroupActionButton(BrandMenuIconKind.Remove, "移除分组", () => RemoveLauncherGroup(group), danger: true));
            Grid.SetColumn(groupActions, 1);
            header.Children.Add(groupActions);
            stack.Children.Add(header);

            if (tools.Children.Count == 0)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = "右键添加或拖入功能",
                    FontSize = 12,
                    Margin = new Thickness(0, 6, 0, 0),
                    Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme))
                });
            }
            else
            {
                stack.Children.Add(tools);
            }

            card.Child = stack;
            card.ContextMenu = CreateLauncherGroupContextMenu(group, StartInlineRename);
            return card;
        }

        private Button CreateLauncherGroupActionButton(BrandMenuIconKind iconKind, string tooltip, Action action, bool danger = false)
        {
            var button = new Button
            {
                Width = 24,
                Height = 24,
                Padding = new Thickness(0),
                Margin = new Thickness(4, 0, 0, 0),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Content = CreateBrandMenuIcon(iconKind, danger ? DockPalette.Danger : DockPalette.MenuIcon(_isLightTheme)),
                ToolTip = tooltip,
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreatePillButtonTemplate(4);
            button.Click += (sender, args) =>
            {
                action();
                args.Handled = true;
            };
            return button;
        }

        private Button CreateLauncherQuickToolButton(LauncherTool tool, bool pinnedStyle)
        {
            var button = new Button
            {
                Width = 40,
                Height = 40,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 8, 8),
                Background = new SolidColorBrush(pinnedStyle ? DockPalette.ActiveBackground(_isLightTheme) : DockPalette.ToolbarQuickButtonBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(pinnedStyle ? DockPalette.ActiveIcon : DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Content = CreateBrandMenuIcon(tool.IconKind, pinnedStyle ? DockPalette.ActiveIcon : DockPalette.MenuIcon(_isLightTheme)),
                ToolTip = tool.Title,
                ContextMenu = CreateLauncherContextMenu(tool),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null,
                Tag = tool.Key
            };
            button.Template = CreatePillButtonTemplate(4);
            button.Click += (sender, args) => LaunchTool(tool);
            button.PreviewMouseMove += (sender, args) =>
            {
                if (args.LeftButton == MouseButtonState.Pressed)
                {
                    DragDrop.DoDragDrop(button, tool.Key, DragDropEffects.Move);
                }
            };
            return button;
        }

        private Border CreateLauncherShelfToolButton(LauncherTool tool, LauncherToolMenuScope scope)
        {
            var border = new Border
            {
                Width = 76,
                Height = 74,
                Margin = new Thickness(0, 0, 10, 4),
                Padding = new Thickness(4),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(6),
                Cursor = System.Windows.Input.Cursors.Arrow,
                Tag = tool.Key,
                ContextMenu = scope == LauncherToolMenuScope.Market ? null : CreateLauncherContextMenu(tool, scope)
            };
            border.MouseLeftButtonUp += (sender, args) =>
            {
                if (scope == LauncherToolMenuScope.Fixed && string.Equals(_launcherFixedDragKey, tool.Key, StringComparison.Ordinal))
                {
                    if (_launcherFixedDragActive)
                    {
                        EndLauncherFixedDrag(commit: true, args.GetPosition(GetLauncherFixedDragCoordinateTarget(border)));
                        args.Handled = true;
                        return;
                    }

                    CancelLauncherFixedDrag();
                }

                if (_launcherSuppressNextLaunch)
                {
                    _launcherSuppressNextLaunch = false;
                    args.Handled = true;
                    return;
                }

                LaunchTool(tool);
            };
            border.MouseEnter += (sender, args) =>
            {
                if (scope == LauncherToolMenuScope.Fixed && _launcherFixedDragActive && ReferenceEquals(border, _launcherFixedDraggedElement))
                {
                    return;
                }

                border.Background = new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme));
            };
            border.MouseLeave += (sender, args) =>
            {
                border.Background = Brushes.Transparent;
            };
            if (scope == LauncherToolMenuScope.Fixed)
            {
                border.MouseLeftButtonDown += (sender, args) =>
                {
                    if (args.ButtonState != MouseButtonState.Pressed)
                    {
                        return;
                    }

                    _launcherFixedDragKey = tool.Key;
                    _launcherFixedDragStartPoint = args.GetPosition(GetLauncherFixedDragCoordinateTarget(border));
                    _launcherFixedDragActive = false;
                    _launcherFixedDraggedElement = border;
                    _launcherFixedDraggedSourceVisualApplied = false;
                    _launcherFixedDragPointerOffset = GetLauncherFixedDragPointerOffset(border, _launcherFixedDragStartPoint);
                    border.CaptureMouse();
                };
                border.MouseMove += (sender, args) =>
                {
                    if (!string.Equals(_launcherFixedDragKey, tool.Key, StringComparison.Ordinal))
                    {
                        return;
                    }

                    if (args.LeftButton != MouseButtonState.Pressed)
                    {
                        CancelLauncherFixedDrag();
                        return;
                    }

                    UpdateLauncherFixedDrag(
                        args.GetPosition(GetLauncherFixedDragCoordinateTarget(border)));
                };
                border.LostMouseCapture += (sender, args) =>
                {
                    if (string.Equals(_launcherFixedDragKey, tool.Key, StringComparison.Ordinal))
                    {
                        CancelLauncherFixedDrag();
                    }
                };
            }

            var grid = new Grid();
            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            stack.Children.Add(CreateLauncherToolIcon(tool));
            stack.Children.Add(new TextBlock
            {
                Text = tool.Title,
                Margin = new Thickness(0, 5, 0, 0),
                FontSize = 12,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.Wrap,
                LineHeight = 14,
                MaxHeight = 30,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
            });
            grid.Children.Add(stack);

            border.Child = grid;
            return border;
        }

        private void ApplyLauncherFixedDraggedSourceVisual(LauncherTool tool)
        {
            if (_launcherFixedDraggedElement == null)
            {
                return;
            }

            if (_launcherFixedDraggedSourceVisualApplied)
            {
                return;
            }

            _launcherFixedDraggedElement.Background = Brushes.Transparent;
            _launcherFixedDraggedElement.BorderBrush = Brushes.Transparent;
            _launcherFixedDraggedElement.BorderThickness = new Thickness(0);
            _launcherFixedDraggedElement.RenderTransform = new TranslateTransform();
            _launcherFixedDraggedElement.RenderTransformOrigin = new Point(0, 0);
            Panel.SetZIndex(_launcherFixedDraggedElement, 20);

            var icon = CreateBrandMenuIcon(tool.IconKind, DockPalette.MenuIcon(_isLightTheme));
            icon.Width = 24;
            icon.Height = 24;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;

            _launcherFixedDraggedElement.Child = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                Children =
                {
                    icon
                }
            };
            _launcherFixedDraggedSourceVisualApplied = true;
        }

        private Point GetLauncherFixedDragPointerOffset(FrameworkElement element, Point pointerPoint)
        {
            if (_launcherPinnedPanel == null)
            {
                return new Point(element.ActualWidth / 2, element.ActualHeight / 2);
            }

            var elementPoint = element.TransformToAncestor(_launcherPinnedPanel).Transform(new Point(0, 0));
            return new Point(
                Math.Max(0, Math.Min(element.ActualWidth, pointerPoint.X - elementPoint.X)),
                Math.Max(0, Math.Min(element.ActualHeight, pointerPoint.Y - elementPoint.Y)));
        }

        private void UpdateLauncherFixedDraggedElementPosition(Point pointerPoint)
        {
            if (_launcherPinnedPanel == null || _launcherFixedDraggedElement == null)
            {
                return;
            }

            if (!(_launcherFixedDraggedElement.RenderTransform is TranslateTransform transform))
            {
                transform = new TranslateTransform();
                _launcherFixedDraggedElement.RenderTransform = transform;
            }

            var transformedPoint = _launcherFixedDraggedElement.TransformToAncestor(_launcherPinnedPanel).Transform(new Point(0, 0));
            var layoutX = transformedPoint.X - transform.X;
            var layoutY = transformedPoint.Y - transform.Y;
            transform.X = pointerPoint.X - _launcherFixedDragPointerOffset.X - layoutX;
            transform.Y = pointerPoint.Y - _launcherFixedDragPointerOffset.Y - layoutY;
        }

        private Rect GetLauncherPinnedVisualRect(FrameworkElement element)
        {
            if (_launcherPinnedPanel == null)
            {
                return Rect.Empty;
            }

            var position = element.TransformToAncestor(_launcherPinnedPanel).Transform(new Point(0, 0));
            return new Rect(position, new Size(element.ActualWidth, element.ActualHeight));
        }

        private Rect GetLauncherPinnedLayoutRect(FrameworkElement element)
        {
            var visualRect = GetLauncherPinnedVisualRect(element);
            if (visualRect.IsEmpty)
            {
                return visualRect;
            }

            if (element.RenderTransform is TranslateTransform transform)
            {
                return new Rect(
                    new Point(visualRect.Left - transform.X, visualRect.Top - transform.Y),
                    visualRect.Size);
            }

            return visualRect;
        }

        private Dictionary<UIElement, Rect> CaptureLauncherPinnedItemRects()
        {
            var rects = new Dictionary<UIElement, Rect>();
            if (_launcherPinnedPanel == null)
            {
                return rects;
            }

            foreach (UIElement child in _launcherPinnedPanel.Children)
            {
                if (ReferenceEquals(child, _launcherDragIndicator))
                {
                    continue;
                }

                if (child is FrameworkElement element)
                {
                    rects[child] = GetLauncherPinnedVisualRect(element);
                }
            }

            return rects;
        }

        private void AnimateLauncherPinnedReorder(Dictionary<UIElement, Rect> beforeRects)
        {
            if (_launcherPinnedPanel == null || beforeRects.Count == 0)
            {
                return;
            }

            _launcherPinnedPanel.UpdateLayout();
            foreach (UIElement child in _launcherPinnedPanel.Children)
            {
                if (ReferenceEquals(child, _launcherFixedDraggedElement) || !beforeRects.TryGetValue(child, out var before))
                {
                    continue;
                }

                if (!(child is FrameworkElement element))
                {
                    continue;
                }

                var after = GetLauncherPinnedLayoutRect(element);
                if (after.IsEmpty)
                {
                    continue;
                }

                var deltaX = before.Left - after.Left;
                var deltaY = before.Top - after.Top;
                if (Math.Abs(deltaX) < 0.5 && Math.Abs(deltaY) < 0.5)
                {
                    continue;
                }

                var transform = element.RenderTransform as TranslateTransform;
                if (transform == null)
                {
                    transform = new TranslateTransform();
                    element.RenderTransform = transform;
                    element.RenderTransformOrigin = new Point(0, 0);
                }

                transform.BeginAnimation(TranslateTransform.XProperty, null);
                transform.BeginAnimation(TranslateTransform.YProperty, null);
                transform.X = deltaX;
                transform.Y = deltaY;

                var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
                var duration = TimeSpan.FromMilliseconds(150);
                transform.BeginAnimation(
                    TranslateTransform.XProperty,
                    new DoubleAnimation(0, duration) { EasingFunction = easing });
                transform.BeginAnimation(
                    TranslateTransform.YProperty,
                    new DoubleAnimation(0, duration) { EasingFunction = easing });
            }
        }

        private void UpdateLauncherFixedDrag(Point point)
        {
            var sourceKey = _launcherFixedDragKey ?? string.Empty;
            if (_launcherPinnedPanel == null || string.IsNullOrWhiteSpace(sourceKey))
            {
                return;
            }

            if (!_launcherFixedDragActive)
            {
                var deltaX = Math.Abs(point.X - _launcherFixedDragStartPoint.X);
                var deltaY = Math.Abs(point.Y - _launcherFixedDragStartPoint.Y);
                if (deltaX < 4 && deltaY < 4)
                {
                    return;
                }

                _launcherFixedDragActive = true;
            }

            var tool = FindLauncherTool(sourceKey);
            if (tool != null)
            {
                ApplyLauncherFixedDraggedSourceVisual(tool);
            }

            var insertionIndex = GetLauncherFixedInsertionIndex(point, sourceKey);
            MoveLauncherFixedDraggedElementToIndex(insertionIndex, sourceKey);
            UpdateLauncherFixedDraggedElementPosition(point);
            UpdateLauncherFixedDragHover(point, sourceKey);
        }

        private void UpdateLauncherFixedDragHover(Point point, string sourceKey)
        {
            var hoverElement = FindLauncherFixedHoverElement(point, sourceKey);
            if (ReferenceEquals(_launcherFixedDragHoverElement, hoverElement))
            {
                return;
            }

            ClearLauncherFixedDragHover();
            _launcherFixedDragHoverElement = hoverElement;
            if (_launcherFixedDragHoverElement != null)
            {
                _launcherFixedDragHoverElement.Background = new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme));
            }
        }

        private Border? FindLauncherFixedHoverElement(Point point, string sourceKey)
        {
            if (_launcherPinnedPanel == null)
            {
                return null;
            }

            foreach (UIElement child in _launcherPinnedPanel.Children)
            {
                if (ReferenceEquals(child, _launcherDragIndicator) || ReferenceEquals(child, _launcherFixedDraggedElement))
                {
                    continue;
                }

                if (child is Border border
                    && border.Tag is string key
                    && !string.Equals(key, sourceKey, StringComparison.Ordinal))
                {
                    var rect = GetLauncherPinnedVisualRect(border);
                    if (!rect.IsEmpty && rect.Contains(point))
                    {
                        return border;
                    }
                }
            }

            return null;
        }

        private void ClearLauncherFixedDragHover()
        {
            if (_launcherFixedDragHoverElement != null && !ReferenceEquals(_launcherFixedDragHoverElement, _launcherFixedDraggedElement))
            {
                _launcherFixedDragHoverElement.Background = Brushes.Transparent;
            }

            _launcherFixedDragHoverElement = null;
        }

        private void EndLauncherFixedDrag(bool commit, Point point)
        {
            var sourceKey = _launcherFixedDragKey ?? string.Empty;
            if (string.IsNullOrWhiteSpace(sourceKey))
            {
                CancelLauncherFixedDrag();
                return;
            }

            var insertionIndex = GetLauncherFixedInsertionIndex(point, sourceKey);
            _launcherFixedDragKey = null;
            _launcherFixedDragActive = false;
            ClearLauncherFixedDragHover();
            _launcherFixedDraggedElement = null;
            _launcherFixedDraggedSourceVisualApplied = false;
            ClearLauncherDragPreview();

            if (Mouse.Captured is UIElement captured)
            {
                captured.ReleaseMouseCapture();
            }

            if (commit)
            {
                _launcherSuppressNextLaunch = true;
                ReorderLauncherFavoriteToIndex(sourceKey, insertionIndex);
            }
        }

        private void CancelLauncherFixedDrag()
        {
            var wasActive = _launcherFixedDragActive;
            _launcherFixedDragKey = null;
            _launcherFixedDragActive = false;
            ClearLauncherFixedDragHover();
            _launcherFixedDraggedElement = null;
            _launcherFixedDraggedSourceVisualApplied = false;
            ClearLauncherDragPreview();

            if (Mouse.Captured is UIElement captured)
            {
                captured.ReleaseMouseCapture();
            }

            if (wasActive)
            {
                RefreshLauncherContent();
            }
        }

        private int GetLauncherFixedInsertionIndex(Point point, string sourceKey)
        {
            if (_launcherPinnedPanel == null)
            {
                return 0;
            }

            var visualItems = new List<Rect>();
            foreach (UIElement child in _launcherPinnedPanel.Children)
            {
                if (ReferenceEquals(child, _launcherDragIndicator))
                {
                    continue;
                }

                if (child is FrameworkElement element
                    && element.Tag is string key
                    && !string.Equals(key, sourceKey, StringComparison.Ordinal))
                {
                    var rect = GetLauncherPinnedLayoutRect(element);
                    if (!rect.IsEmpty)
                    {
                        visualItems.Add(rect);
                    }
                }
            }

            visualItems.Sort((left, right) => left.Left.CompareTo(right.Left));
            for (var index = 0; index < visualItems.Count; index++)
            {
                var rect = visualItems[index];
                if (point.X < rect.Left + rect.Width / 2)
                {
                    return index;
                }
            }

            return visualItems.Count;
        }

        private void MoveLauncherFixedDraggedElementToIndex(int insertionIndex, string sourceKey)
        {
            if (_launcherPinnedPanel == null || _launcherFixedDraggedElement == null)
            {
                return;
            }

            if (!_launcherPinnedPanel.Children.Contains(_launcherFixedDraggedElement))
            {
                return;
            }

            var targetChildIndex = GetLauncherIndicatorChildIndex(_launcherPinnedPanel, insertionIndex, sourceKey);
            var currentIndex = _launcherPinnedPanel.Children.IndexOf(_launcherFixedDraggedElement);
            if (currentIndex < 0)
            {
                return;
            }

            if (targetChildIndex > currentIndex)
            {
                targetChildIndex--;
            }

            targetChildIndex = Math.Max(0, Math.Min(targetChildIndex, _launcherPinnedPanel.Children.Count - 1));
            if (targetChildIndex == currentIndex)
            {
                return;
            }

            var beforeRects = CaptureLauncherPinnedItemRects();
            _launcherPinnedPanel.Children.RemoveAt(currentIndex);
            _launcherPinnedPanel.Children.Insert(targetChildIndex, _launcherFixedDraggedElement);
            AnimateLauncherPinnedReorder(beforeRects);
        }

        private IInputElement GetLauncherFixedDragCoordinateTarget(IInputElement fallback)
        {
            return _launcherPinnedPanel ?? fallback;
        }

        private UIElement CreateLauncherToolIcon(LauncherTool tool)
        {
            var icon = CreateBrandMenuIcon(tool.IconKind, DockPalette.MenuIcon(_isLightTheme));
            icon.Width = 22;
            icon.Height = 22;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            return new Border
            {
                Width = 34,
                Height = 34,
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.LauncherIconTileBackground(_isLightTheme)),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = icon
            };
        }

        private UIElement CreateLauncherEmptyQuickSlot(string tooltip)
        {
            var border = new Border
            {
                Width = 40,
                Height = 40,
                Margin = new Thickness(0, 0, 8, 8),
                Background = Brushes.Transparent,
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                ToolTip = tooltip,
                Child = new TextBlock
                {
                    Text = "+",
                    FontSize = 16,
                    Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            return border;
        }

        private UIElement CreateLauncherToolbar()
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var mode = new StackPanel { Orientation = Orientation.Horizontal };
            mode.Children.Add(CreateLauncherModeButton("仅图标", "Icon"));
            mode.Children.Add(CreateLauncherModeButton("图标+名称", "IconText"));
            grid.Children.Add(mode);

            var createGroup = new Button
            {
                Height = 28,
                Padding = new Thickness(12, 0, 12, 0),
                Content = "创建分组",
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            createGroup.Template = CreateBrandMenuButtonTemplate();
            createGroup.Click += (sender, args) => CreateLauncherGroup();
            Grid.SetColumn(createGroup, 2);
            grid.Children.Add(createGroup);
            return grid;
        }

        private Button CreateLauncherModeButton(string text, string mode)
        {
            var active = string.Equals(_config.Launcher.DisplayMode, mode, StringComparison.OrdinalIgnoreCase);
            var button = new Button
            {
                Height = 28,
                MinWidth = 78,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0, 0, 6, 0),
                Content = text,
                Foreground = new SolidColorBrush(active ? Colors.White : DockPalette.SecondaryText(_isLightTheme)),
                Background = new SolidColorBrush(active ? DockPalette.ActiveIcon : DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(active ? DockPalette.ActiveIcon : DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            button.Template = CreatePillButtonTemplate(4);
            button.Click += (sender, args) =>
            {
                _config.Launcher.DisplayMode = mode;
                SaveConfig();
                RefreshLauncherContent();
            };
            return button;
        }

        private Button CreateLauncherViewToggleButton()
        {
            var iconOnly = string.Equals(_config.Launcher.DisplayMode, "Icon", StringComparison.OrdinalIgnoreCase);
            var nextMode = iconOnly ? "IconText" : "Icon";
            var currentText = iconOnly ? "仅图标" : "图标+名称";
            var button = new Button
            {
                Height = 28,
                Width = 28,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 10, 0),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Arrow,
                ToolTip = "视图切换：" + currentText
            };
            button.Template = CreatePillButtonTemplate(4);

            var icon = CreateBrandMenuIcon(iconOnly ? BrandMenuIconKind.View : BrandMenuIconKind.Layout, DockPalette.MenuIcon(_isLightTheme));
            icon.Width = 15;
            icon.Height = 15;
            button.Content = icon;
            button.Click += (sender, args) =>
            {
                _config.Launcher.DisplayMode = nextMode;
                SaveConfig();
                RefreshLauncherHeader();
            };
            return button;
        }

        private void RefreshLauncherHeader()
        {
            if (_launcherWindow != null)
            {
                _launcherWindow.Content = CreateLauncherContent();
                RefreshLauncherContent();
            }
        }

        private void AddLauncherSection(string title, Panel content)
        {
            var header = new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                Margin = new Thickness(0, 4, 0, 0)
            };
            _launcherContentHost?.Children.Add(header);
            _launcherContentHost?.Children.Add(content);
        }

        private Border CreateLauncherToolCard(LauncherTool tool)
        {
            var iconOnly = string.Equals(_config.Launcher.DisplayMode, "Icon", StringComparison.OrdinalIgnoreCase);
            var border = new Border
            {
                Width = iconOnly ? 72 : 124,
                Height = iconOnly ? 72 : 82,
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(8, 7, 8, 7),
                Background = new SolidColorBrush(DockPalette.ToolbarQuickButtonBackground(_isLightTheme)),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Cursor = System.Windows.Input.Cursors.Arrow,
                Tag = tool.Key,
                ContextMenu = CreateLauncherContextMenu(tool)
            };
            border.MouseLeftButtonUp += (sender, args) =>
            {
                if (_launcherSuppressNextLaunch)
                {
                    _launcherSuppressNextLaunch = false;
                    args.Handled = true;
                    return;
                }

                LaunchTool(tool);
            };
            border.MouseEnter += (sender, args) =>
            {
                border.Background = new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme));
                border.BorderBrush = new SolidColorBrush(DockPalette.ActiveIcon);
            };
            border.MouseLeave += (sender, args) =>
            {
                border.Background = new SolidColorBrush(DockPalette.ToolbarQuickButtonBackground(_isLightTheme));
                border.BorderBrush = Brushes.Transparent;
            };
            border.PreviewMouseMove += (sender, args) =>
            {
                if (args.LeftButton == MouseButtonState.Pressed)
                {
                    _launcherDragSourceKey = tool.Key;
                    ShowLauncherDragPreview(tool, args.GetPosition(_launcherWindow ?? _panelWindow));
                    try
                    {
                        DragDrop.DoDragDrop(border, tool.Key, DragDropEffects.Move);
                    }
                    finally
                    {
                        _launcherDragSourceKey = null;
                        _launcherSuppressNextLaunch = true;
                        ClearLauncherDragIndicator();
                        ClearLauncherDragPreview();
                    }
                }
            };
            border.GiveFeedback += (sender, args) =>
            {
                args.UseDefaultCursors = false;
                Mouse.SetCursor(args.Effects == DragDropEffects.None ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.Hand);
                args.Handled = true;
            };
            border.AllowDrop = true;
            border.Drop += OnLauncherToolCardDrop;

            var grid = new Grid();
            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            stack.Children.Add(CreateLauncherToolIcon(tool));

            if (!iconOnly)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = tool.Title,
                    Margin = new Thickness(0, 8, 0, 0),
                    FontSize = 12,
                    TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
                });
            }

            grid.Children.Add(stack);

            border.Child = grid;
            return border;
        }

        private ContextMenu CreateLauncherContextMenu(LauncherTool tool)
        {
            return CreateLauncherContextMenu(tool, LauncherToolMenuScope.Market);
        }

        private ContextMenu CreateLauncherContextMenu(LauncherTool tool, LauncherToolMenuScope scope)
        {
            var menu = new ContextMenu
            {
                Padding = new Thickness(6),
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
            };
            menu.Template = CreateLauncherContextMenuTemplate(_isLightTheme);
            menu.Opened += (sender, args) => _launcherContextMenuOpen = true;
            menu.Closed += (sender, args) => _launcherContextMenuOpen = false;
            menu.Resources.Add(typeof(MenuItem), CreateLauncherMenuItemStyle());
            menu.Resources.Add(typeof(Separator), CreateLauncherMenuSeparatorStyle());

            if (scope == LauncherToolMenuScope.Recent)
            {
                menu.Items.Add(CreateLauncherMenuItem("从最近使用中移除", BrandMenuIconKind.Remove, () => RemoveLauncherRecent(tool.Key), danger: true));
                menu.Items.Add(CreateLauncherMenuItem(IsLauncherFavorite(tool.Key) ? "从已固定中移除" : "固定到已固定", BrandMenuIconKind.Favorite, () => ToggleLauncherFavorite(tool.Key)));
                menu.Items.Add(CreateLauncherMenuItem(IsLauncherPinned(tool.Key) ? "取消固定到工具条" : "固定到工具条", BrandMenuIconKind.Pin, () => ToggleLauncherPinned(tool.Key)));
                return menu;
            }

            if (scope == LauncherToolMenuScope.Fixed)
            {
                menu.Items.Add(CreateLauncherMenuItem("移动到顶部", BrandMenuIconKind.Top, () => MoveLauncherFavoriteToTop(tool.Key)));
                menu.Items.Add(CreateLauncherMenuItem("取消固定", BrandMenuIconKind.Remove, () => ToggleLauncherFavorite(tool.Key), danger: true));
                menu.Items.Add(CreateLauncherMenuItem(IsLauncherPinned(tool.Key) ? "取消固定到工具条" : "固定到工具条", BrandMenuIconKind.Pin, () => ToggleLauncherPinned(tool.Key)));
                return menu;
            }

            menu.Items.Add(CreateLauncherMenuItem(IsLauncherFavorite(tool.Key) ? "从已固定中移除" : "固定到已固定", BrandMenuIconKind.Favorite, () => ToggleLauncherFavorite(tool.Key)));
            menu.Items.Add(CreateLauncherMenuItem(IsLauncherPinned(tool.Key) ? "取消固定到工具条" : "固定到工具条", BrandMenuIconKind.Pin, () => ToggleLauncherPinned(tool.Key)));
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateLauncherMenuItem("从启动台移除", BrandMenuIconKind.Remove, () => RemoveLauncherTool(tool.Key), danger: true));
            return menu;
        }

        private ContextMenu CreateLauncherGroupContextMenu(string group, Action renameAction)
        {
            var menu = new ContextMenu
            {
                Padding = new Thickness(6),
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
            };
            menu.Template = CreateLauncherContextMenuTemplate(_isLightTheme);
            menu.Opened += (sender, args) => _launcherContextMenuOpen = true;
            menu.Closed += (sender, args) => _launcherContextMenuOpen = false;
            menu.Resources.Add(typeof(MenuItem), CreateLauncherMenuItemStyle());
            menu.Resources.Add(typeof(Separator), CreateLauncherMenuSeparatorStyle());
            menu.Items.Add(CreateLauncherMenuItem("重命名分组", BrandMenuIconKind.Edit, renameAction));
            menu.Items.Add(new Separator());
            menu.Items.Add(CreateLauncherMenuItem("移除分组", BrandMenuIconKind.Remove, () => RemoveLauncherGroup(group), danger: true));
            return menu;
        }

        private MenuItem CreateLauncherSubMenu(string text, BrandMenuIconKind iconKind)
        {
            return new MenuItem
            {
                Header = CreateLauncherMenuHeader(text, iconKind, danger: false),
                FontSize = 13,
                Padding = new Thickness(0),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
        }

        private MenuItem CreateLauncherMenuItem(string text, BrandMenuIconKind iconKind, Action action, bool danger = false)
        {
            var item = CreateLauncherSubMenu(text, iconKind);
            item.Tag = danger ? "danger" : null;
            item.Click += (sender, args) => action();
            return item;
        }

        private UIElement CreateLauncherMenuHeader(string text, BrandMenuIconKind iconKind, bool danger)
        {
            var color = danger ? DockPalette.Danger : DockPalette.MenuIcon(_isLightTheme);
            var grid = new Grid
            {
                Width = 158,
                Height = 30,
                Margin = new Thickness(0)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = CreateBrandMenuIcon(iconKind, color);
            icon.Width = 16;
            icon.Height = 16;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var label = new TextBlock
            {
                Text = text,
                FontSize = 13,
                Foreground = new SolidColorBrush(danger ? DockPalette.Danger : DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(6, 0, 8, 0)
            };
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);
            return grid;
        }

        private Style CreateLauncherMenuItemStyle()
        {
            var style = new Style(typeof(MenuItem));
            style.Setters.Add(new Setter(FrameworkElement.OverridesDefaultStyleProperty, true));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(DockPalette.Text(_isLightTheme))));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 1, 0, 1)));
            style.Setters.Add(new Setter(Control.TemplateProperty, CreateLauncherMenuItemTemplate(_isLightTheme)));
            return style;
        }

        private static ControlTemplate CreateLauncherContextMenuTemplate(bool light)
        {
            var template = new ControlTemplate(typeof(ContextMenu));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.SetValue(Border.BackgroundProperty, new SolidColorBrush(DockPalette.PopupBackground(light)));
            border.SetValue(Border.BorderBrushProperty, new SolidColorBrush(DockPalette.PopupBorder(light)));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));

            var items = new FrameworkElementFactory(typeof(ItemsPresenter));
            items.SetValue(KeyboardNavigation.DirectionalNavigationProperty, KeyboardNavigationMode.Cycle);
            border.AppendChild(items);
            template.VisualTree = border;
            return template;
        }

        private static ControlTemplate CreateLauncherMenuItemTemplate(bool light)
        {
            var template = new ControlTemplate(typeof(MenuItem));
            var grid = new FrameworkElementFactory(typeof(Grid));

            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "LauncherMenuItemBorder";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            border.SetValue(Border.PaddingProperty, new Thickness(6, 0, 6, 0));

            var dock = new FrameworkElementFactory(typeof(DockPanel));
            var arrow = new FrameworkElementFactory(typeof(TextBlock));
            arrow.Name = "LauncherMenuArrow";
            arrow.SetValue(TextBlock.TextProperty, "›");
            arrow.SetValue(TextBlock.FontSizeProperty, 16.0);
            arrow.SetValue(TextBlock.WidthProperty, 10.0);
            arrow.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrow.SetValue(TextBlock.ForegroundProperty, new TemplateBindingExtension(Control.ForegroundProperty));
            arrow.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            arrow.SetValue(DockPanel.DockProperty, Dock.Right);
            dock.AppendChild(arrow);

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            dock.AppendChild(presenter);

            border.AppendChild(dock);
            grid.AppendChild(border);

            var popup = new FrameworkElementFactory(typeof(Popup));
            popup.Name = "PART_Popup";
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Right);
            popup.SetValue(Popup.IsOpenProperty, new TemplateBindingExtension(MenuItem.IsSubmenuOpenProperty));
            popup.SetValue(Popup.FocusableProperty, false);

            var submenuBorder = new FrameworkElementFactory(typeof(Border));
            submenuBorder.SetValue(Border.PaddingProperty, new Thickness(6));
            submenuBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            submenuBorder.SetValue(Border.BackgroundProperty, new SolidColorBrush(DockPalette.PopupBackground(light)));
            submenuBorder.SetValue(Border.BorderBrushProperty, new SolidColorBrush(DockPalette.PopupBorder(light)));
            submenuBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));

            var items = new FrameworkElementFactory(typeof(ItemsPresenter));
            submenuBorder.AppendChild(items);
            popup.AppendChild(submenuBorder);
            grid.AppendChild(popup);

            template.VisualTree = grid;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(
                Border.BackgroundProperty,
                new SolidColorBrush(Color.FromArgb(26, 7, 193, 96)),
                "LauncherMenuItemBorder"));
            template.Triggers.Add(hover);

            var hasItems = new Trigger { Property = ItemsControl.HasItemsProperty, Value = true };
            hasItems.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "LauncherMenuArrow"));
            template.Triggers.Add(hasItems);

            return template;
        }

        private Style CreateLauncherMenuSeparatorStyle()
        {
            var style = new Style(typeof(Separator));
            style.Setters.Add(new Setter(Control.TemplateProperty, CreateLauncherMenuSeparatorTemplate(_isLightTheme)));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(6, 5, 6, 5)));
            return style;
        }

        private static ControlTemplate CreateLauncherMenuSeparatorTemplate(bool light)
        {
            var template = new ControlTemplate(typeof(Separator));
            var line = new FrameworkElementFactory(typeof(Border));
            line.SetValue(FrameworkElement.HeightProperty, 1.0);
            line.SetValue(Border.BackgroundProperty, new SolidColorBrush(DockPalette.Separator(light)));
            template.VisualTree = line;
            return template;
        }

        private void LaunchTool(LauncherTool tool)
        {
            AddUniqueFirst(_config.Launcher.RecentToolKeys, tool.Key, 8);
            SaveConfig();
            RefreshLauncherRecentDockButtons();
            RefreshLauncherContent();
            NativeToolWindowManager.SetTheme(_isLightTheme ? NativePanelThemeMode.Light : NativePanelThemeMode.Dark);
            NativeToolWindowManager.OpenTool(tool.NativeToolKey, tool.Title, _launcherWindow ?? _panelWindow);
            _logger.Info("Launcher tool opened: " + tool.Key);
        }

        // 品牌面板“我的账号”页的真实入口：打开原生账号面板，不再展示假数据。
        private void OpenAccountPanel()
        {
            NativeToolWindowManager.SetTheme(_isLightTheme ? NativePanelThemeMode.Light : NativePanelThemeMode.Dark);
            NativeToolWindowManager.OpenTool(
                NativeToolWindowManager.Account,
                "我的账号",
                _brandPanelWindow ?? _launcherWindow ?? _panelWindow);
            _logger.Info("Brand account panel opened.");
        }

        private void ToggleLauncherPinned(string key)
        {
            if (_config.Launcher.PinnedToolKeys.Contains(key))
            {
                _config.Launcher.PinnedToolKeys.Remove(key);
            }
            else
            {
                AddUniqueFirst(_config.Launcher.PinnedToolKeys, key, MaxLauncherPinnedDockItems);
            }

            SaveConfig();
            RefreshLauncherPinnedDockButtons();
            RefreshLauncherRecentDockButtons();
            RefreshLauncherContent();
        }

        private void ToggleLauncherFavorite(string key)
        {
            if (_config.Launcher.FavoriteToolKeys.Contains(key))
            {
                _config.Launcher.FavoriteToolKeys.Remove(key);
            }
            else
            {
                AddUniqueFirst(_config.Launcher.FavoriteToolKeys, key, 24);
            }

            SaveConfig();
            RefreshLauncherContent();
        }

        private void MoveLauncherFavoriteToTop(string key)
        {
            if (!_config.Launcher.FavoriteToolKeys.Contains(key))
            {
                return;
            }

            AddUniqueFirst(_config.Launcher.FavoriteToolKeys, key, 24);
            SaveConfig();
            RefreshLauncherContent();
        }

        private void RemoveLauncherRecent(string key)
        {
            if (!_config.Launcher.RecentToolKeys.Remove(key))
            {
                return;
            }

            SaveConfig();
            RefreshLauncherRecentDockButtons();
            RefreshLauncherContent();
        }

        private string CreateLauncherGroup()
        {
            var fallback = GetNextLauncherGroupName();
            var name = PromptLauncherGroupName(fallback);
            name = name == null ? string.Empty : name.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                return string.Empty;
            }

            var groupName = GetUniqueLauncherGroupName(name, null);

            _config.Launcher.Groups.Add(groupName);
            _config.Launcher.GroupTools[groupName] = new List<string>();
            SaveConfig();
            RefreshLauncherContent();
            return groupName;
        }

        private string GetNextLauncherGroupName()
        {
            var index = _config.Launcher.Groups.Count + 1;
            var name = "分组 " + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            while (_config.Launcher.Groups.Contains(name))
            {
                index++;
                name = "分组 " + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return name;
        }

        private void ApplyLauncherGroupRename(string group, string name)
        {
            if (string.IsNullOrWhiteSpace(group) || !_config.Launcher.Groups.Contains(group))
            {
                return;
            }

            name = name == null ? string.Empty : name.Trim();
            if (string.IsNullOrWhiteSpace(name) || string.Equals(name, group, StringComparison.Ordinal))
            {
                return;
            }

            var newName = GetUniqueLauncherGroupName(name, group);
            for (var index = 0; index < _config.Launcher.Groups.Count; index++)
            {
                if (string.Equals(_config.Launcher.Groups[index], group, StringComparison.Ordinal))
                {
                    _config.Launcher.Groups[index] = newName;
                    break;
                }
            }

            if (_config.Launcher.GroupTools.TryGetValue(group, out var keys))
            {
                _config.Launcher.GroupTools.Remove(group);
                _config.Launcher.GroupTools[newName] = keys;
            }
            else
            {
                _config.Launcher.GroupTools[newName] = new List<string>();
            }

            SaveConfig();
            RefreshLauncherContent();
        }

        private void RemoveLauncherGroup(string group)
        {
            if (string.IsNullOrWhiteSpace(group))
            {
                return;
            }

            _config.Launcher.Groups.RemoveAll(item => string.Equals(item, group, StringComparison.Ordinal));
            _config.Launcher.GroupTools.Remove(group);
            SaveConfig();
            RefreshLauncherContent();
        }

        private string GetUniqueLauncherGroupName(string name, string? excludedName)
        {
            var baseName = name.Trim();
            var candidate = baseName;
            var index = 1;
            while (LauncherGroupNameExists(candidate, excludedName))
            {
                candidate = baseName + " " + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
                index++;
            }

            return candidate;
        }

        private bool LauncherGroupNameExists(string name, string? excludedName)
        {
            foreach (var group in _config.Launcher.Groups)
            {
                if (string.Equals(group, excludedName, StringComparison.Ordinal))
                {
                    continue;
                }

                if (string.Equals(group, name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private string? PromptLauncherGroupName(string defaultName)
        {
            var dialog = new Window
            {
                Width = 280,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = _launcherWindow == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
                Owner = _launcherWindow,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                AllowsTransparency = true,
                Background = Brushes.Transparent
            };

            var frame = new Border
            {
                Padding = new Thickness(18),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 22,
                    ShadowDepth = 8,
                    Opacity = 0.18,
                    Color = Colors.Black
                }
            };

            var stack = new StackPanel();
            frame.Child = stack;
            stack.Children.Add(new TextBlock
            {
                Text = "分组名称",
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 10),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
            });

            var input = new TextBox
            {
                Text = defaultName,
                Height = 32,
                Padding = new Thickness(8, 0, 8, 0),
                FontSize = 13,
                BorderThickness = new Thickness(1),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(input);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };
            var cancel = CreateLauncherDialogButton("取消", false);
            cancel.Click += (sender, args) => dialog.DialogResult = false;
            var ok = CreateLauncherDialogButton("确定", true);
            ok.Click += (sender, args) => dialog.DialogResult = true;
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            stack.Children.Add(buttons);

            dialog.Content = frame;
            dialog.Loaded += (sender, args) =>
            {
                input.Focus();
                input.SelectAll();
            };
            frame.MouseLeftButtonDown += (sender, args) =>
            {
                if (args.ButtonState == MouseButtonState.Pressed)
                {
                    dialog.DragMove();
                }
            };

            return dialog.ShowDialog() == true ? input.Text : null;
        }

        private Button CreateLauncherDialogButton(string text, bool primary)
        {
            var button = new Button
            {
                Content = text,
                Width = 72,
                Height = 30,
                Margin = new Thickness(8, 0, 0, 0),
                FontSize = 13,
                Background = new SolidColorBrush(primary ? DockPalette.ActiveIcon : DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(primary ? DockPalette.ActiveIcon : DockPalette.PopupBorder(_isLightTheme)),
                Foreground = new SolidColorBrush(primary ? Colors.White : DockPalette.Text(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            button.Template = CreatePillButtonTemplate(4);
            return button;
        }

        private void AddLauncherToolToGroup(string key, string group)
        {
            if (!_config.Launcher.GroupTools.TryGetValue(group, out var keys))
            {
                keys = new List<string>();
                _config.Launcher.GroupTools[group] = keys;
            }

            if (!keys.Contains(key))
            {
                keys.Add(key);
            }

            SaveConfig();
            RefreshLauncherContent();
        }

        private void RemoveLauncherTool(string key)
        {
            if (!_config.Launcher.RemovedToolKeys.Contains(key))
            {
                _config.Launcher.RemovedToolKeys.Add(key);
            }

            _config.Launcher.PinnedToolKeys.Remove(key);
            _config.Launcher.RecentToolKeys.Remove(key);
            _config.Launcher.FavoriteToolKeys.Remove(key);
            foreach (var group in _config.Launcher.GroupTools.Values)
            {
                group.Remove(key);
            }

            SaveConfig();
            RefreshLauncherPinnedDockButtons();
            RefreshLauncherContent();
        }

        private void OnLauncherToolCardDrop(object sender, DragEventArgs args)
        {
            OnLauncherAllPanelPreviewDrop(sender, args);
        }

        private void OnLauncherAllPanelDrop(object sender, DragEventArgs args)
        {
            var sourceKey = Convert.ToString(args.Data.GetData(typeof(string)));
            if (string.IsNullOrWhiteSpace(sourceKey))
            {
                return;
            }

            ReorderLauncherToolToIndex(sourceKey, GetOrderedLauncherToolKeys().Count);
        }

        private void OnLauncherAllPanelDragOver(object sender, DragEventArgs args)
        {
            if (_launcherAllPanel == null)
            {
                return;
            }

            var sourceKey = Convert.ToString(args.Data.GetData(typeof(string)));
            if (string.IsNullOrWhiteSpace(sourceKey) || FindLauncherTool(sourceKey) == null)
            {
                args.Effects = DragDropEffects.None;
                args.Handled = true;
                return;
            }

            args.Effects = DragDropEffects.Move;
            var tool = FindLauncherTool(sourceKey);
            if (tool != null)
            {
                ShowLauncherDragPreview(tool, args.GetPosition(_launcherWindow ?? _panelWindow));
            }

            var insertionIndex = GetLauncherInsertionIndex(args.GetPosition(_launcherAllPanel), sourceKey);
            ShowLauncherDragIndicator(insertionIndex, sourceKey);
            args.Handled = true;
        }

        private void OnLauncherAllPanelPreviewDrop(object sender, DragEventArgs args)
        {
            if (_launcherAllPanel == null)
            {
                return;
            }

            var sourceKey = Convert.ToString(args.Data.GetData(typeof(string)));
            if (string.IsNullOrWhiteSpace(sourceKey) || FindLauncherTool(sourceKey) == null)
            {
                ClearLauncherDragIndicator();
                return;
            }

            var insertionIndex = GetLauncherInsertionIndex(args.GetPosition(_launcherAllPanel), sourceKey);
            ClearLauncherDragIndicator();
            ClearLauncherDragPreview();
            ReorderLauncherToolToIndex(sourceKey, insertionIndex);
            args.Effects = DragDropEffects.Move;
            args.Handled = true;
        }

        private void OnLauncherAllPanelDragLeave(object sender, DragEventArgs args)
        {
            if (_launcherAllPanel == null)
            {
                return;
            }

            var position = args.GetPosition(_launcherAllPanel);
            if (position.X < 0
                || position.Y < 0
                || position.X > _launcherAllPanel.ActualWidth
                || position.Y > _launcherAllPanel.ActualHeight)
            {
                ClearLauncherDragIndicator();
                ClearLauncherDragPreview();
            }
        }

        private int GetLauncherInsertionIndex(Point point, string sourceKey)
        {
            if (_launcherAllPanel == null)
            {
                return 0;
            }

            return GetLauncherInsertionIndex(_launcherAllPanel, point, sourceKey);
        }

        private int GetLauncherInsertionIndex(WrapPanel panel, Point point, string sourceKey)
        {
            var visualItems = new List<Tuple<string, Rect>>();
            foreach (UIElement child in panel.Children)
            {
                if (ReferenceEquals(child, _launcherDragIndicator))
                {
                    continue;
                }

                if (child is FrameworkElement element
                    && element.Tag is string key
                    && !string.Equals(key, sourceKey, StringComparison.Ordinal))
                {
                    var position = element.TransformToAncestor(panel).Transform(new Point(0, 0));
                    visualItems.Add(Tuple.Create(key, new Rect(position, new Size(element.ActualWidth, element.ActualHeight))));
                }
            }

            if (visualItems.Count == 0)
            {
                return 0;
            }

            var rowTop = double.MaxValue;
            var rowBottom = double.MinValue;
            foreach (var item in visualItems)
            {
                var rect = item.Item2;
                if (point.Y >= rect.Top - 8 && point.Y <= rect.Bottom + 8)
                {
                    rowTop = Math.Min(rowTop, rect.Top);
                    rowBottom = Math.Max(rowBottom, rect.Bottom);
                }
            }

            if (rowTop == double.MaxValue)
            {
                for (var i = 0; i < visualItems.Count; i++)
                {
                    if (point.Y < visualItems[i].Item2.Top)
                    {
                        return i;
                    }
                }

                return visualItems.Count;
            }

            for (var i = 0; i < visualItems.Count; i++)
            {
                var rect = visualItems[i].Item2;
                if (rect.Bottom < rowTop || rect.Top > rowBottom)
                {
                    continue;
                }

                if (point.X < rect.Left + rect.Width / 2)
                {
                    return i;
                }
            }

            for (var i = visualItems.Count - 1; i >= 0; i--)
            {
                var rect = visualItems[i].Item2;
                if (rect.Bottom >= rowTop && rect.Top <= rowBottom)
                {
                    return i + 1;
                }
            }

            return visualItems.Count;
        }

        private void ShowLauncherDragIndicator(int insertionIndex, string sourceKey)
        {
            if (_launcherAllPanel == null)
            {
                return;
            }

            ShowLauncherDragIndicator(
                _launcherAllPanel,
                insertionIndex,
                sourceKey,
                string.Equals(_config.Launcher.DisplayMode, "Icon", StringComparison.OrdinalIgnoreCase) ? 72 : 82);
        }

        private void ShowLauncherDragIndicator(WrapPanel panel, int insertionIndex, string sourceKey, double height)
        {
            if (_launcherDragIndicator == null)
            {
                _launcherDragIndicator = new Border
                {
                    Width = 2,
                    Margin = new Thickness(0, 0, 10, 8),
                    CornerRadius = new CornerRadius(1),
                    Background = new SolidColorBrush(DockPalette.ActiveIcon)
                };
            }

            _launcherDragIndicator.Height = height;
            RemoveLauncherDragIndicatorFromParent();

            var childIndex = GetLauncherIndicatorChildIndex(panel, insertionIndex, sourceKey);
            panel.Children.Insert(childIndex, _launcherDragIndicator);
        }

        private int GetLauncherIndicatorChildIndex(int insertionIndex, string sourceKey)
        {
            if (_launcherAllPanel == null)
            {
                return 0;
            }

            return GetLauncherIndicatorChildIndex(_launcherAllPanel, insertionIndex, sourceKey);
        }

        private int GetLauncherIndicatorChildIndex(WrapPanel panel, int insertionIndex, string sourceKey)
        {
            var visibleIndex = 0;
            for (var childIndex = 0; childIndex < panel.Children.Count; childIndex++)
            {
                var child = panel.Children[childIndex];
                if (ReferenceEquals(child, _launcherDragIndicator))
                {
                    continue;
                }

                if (child is FrameworkElement element
                    && element.Tag is string key
                    && !string.Equals(key, sourceKey, StringComparison.Ordinal))
                {
                    if (visibleIndex >= insertionIndex)
                    {
                        return childIndex;
                    }

                    visibleIndex++;
                }
            }

            return panel.Children.Count;
        }

        private void ClearLauncherDragIndicator()
        {
            RemoveLauncherDragIndicatorFromParent();
        }

        private void RemoveLauncherDragIndicatorFromParent()
        {
            if (_launcherDragIndicator == null)
            {
                return;
            }

            if (_launcherAllPanel != null && _launcherAllPanel.Children.Contains(_launcherDragIndicator))
            {
                _launcherAllPanel.Children.Remove(_launcherDragIndicator);
            }

            if (_launcherPinnedPanel != null && _launcherPinnedPanel.Children.Contains(_launcherDragIndicator))
            {
                _launcherPinnedPanel.Children.Remove(_launcherDragIndicator);
            }
        }

        private void ShowLauncherDragPreview(LauncherTool tool, Point point)
        {
            var placementTarget = GetLauncherDragPreviewPlacementTarget();
            if (placementTarget == null)
            {
                return;
            }

            if (_launcherDragPreviewPopup == null)
            {
                _launcherDragPreviewPopup = new Popup
                {
                    AllowsTransparency = true,
                    IsHitTestVisible = false,
                    Placement = PlacementMode.Relative,
                    PopupAnimation = PopupAnimation.Fade,
                    StaysOpen = true
                };
            }

            _launcherDragPreviewPopup.PlacementTarget = placementTarget;
            if (_launcherDragPreviewFrame == null
                || !string.Equals(_launcherDragPreviewKey, tool.Key, StringComparison.Ordinal))
            {
                _launcherDragPreviewPopup.Child = CreateLauncherDragPreviewFrame(tool);
                _launcherDragPreviewKey = tool.Key;
            }

            _launcherDragPreviewPopup.HorizontalOffset = point.X + 14;
            _launcherDragPreviewPopup.VerticalOffset = point.Y + 14;
            if (!_launcherDragPreviewPopup.IsOpen)
            {
                _launcherDragPreviewPopup.IsOpen = true;
            }
        }

        private UIElement? GetLauncherDragPreviewPlacementTarget()
        {
            return (UIElement?)_launcherWindow ?? _panelWindow;
        }

        private Border CreateLauncherDragPreviewFrame(LauncherTool tool)
        {
            var iconOnly = string.Equals(_config.Launcher.DisplayMode, "Icon", StringComparison.OrdinalIgnoreCase);
            var frame = new Border
            {
                Width = iconOnly ? 72 : 124,
                Height = iconOnly ? 72 : 82,
                Padding = new Thickness(8, 7, 8, 7),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(DockPalette.ToolbarQuickButtonBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.ActiveIcon),
                BorderThickness = new Thickness(1),
                Opacity = 0.96,
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 14,
                    ShadowDepth = 4,
                    Opacity = 0.18,
                    Color = Colors.Black
                }
            };

            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var icon = CreateBrandMenuIcon(tool.IconKind, DockPalette.ActiveIcon);
            icon.Width = 24;
            icon.Height = 24;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(icon);
            if (!iconOnly)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = tool.Title,
                    Margin = new Thickness(0, 8, 0, 0),
                    FontSize = 12,
                    TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
                });
            }

            frame.Child = stack;
            _launcherDragPreviewFrame = frame;
            return frame;
        }

        private void ClearLauncherDragPreview()
        {
            if (_launcherDragPreviewPopup != null)
            {
                _launcherDragPreviewPopup.IsOpen = false;
                _launcherDragPreviewPopup.Child = null;
            }

            _launcherDragPreviewFrame = null;
            _launcherDragPreviewKey = null;
        }

        private void ReorderLauncherTool(string sourceKey, string targetKey)
        {
            var ordered = GetOrderedLauncherToolKeys();
            ordered.Remove(sourceKey);
            var targetIndex = ordered.IndexOf(targetKey);
            if (targetIndex < 0)
            {
                ordered.Add(sourceKey);
            }
            else
            {
                ordered.Insert(targetIndex, sourceKey);
            }

            _config.Launcher.ToolOrder = ordered;
            SaveConfig();
            RefreshLauncherContent();
        }

        private void ReorderLauncherToolToIndex(string sourceKey, int insertionIndex)
        {
            var ordered = GetOrderedLauncherToolKeys();
            if (!ordered.Contains(sourceKey))
            {
                ordered.Add(sourceKey);
            }

            ordered.Remove(sourceKey);
            var targetIndex = Math.Max(0, Math.Min(insertionIndex, ordered.Count));
            ordered.Insert(targetIndex, sourceKey);

            _config.Launcher.ToolOrder = ordered;
            SaveConfig();
            RefreshLauncherContent();
        }

        private void ReorderLauncherFavoriteToIndex(string sourceKey, int insertionIndex)
        {
            if (!_config.Launcher.FavoriteToolKeys.Contains(sourceKey))
            {
                return;
            }

            var ordered = new List<string>();
            foreach (var key in _config.Launcher.FavoriteToolKeys)
            {
                if (FindLauncherTool(key) != null && !ordered.Contains(key))
                {
                    ordered.Add(key);
                }
            }

            ordered.Remove(sourceKey);
            var targetIndex = Math.Max(0, Math.Min(insertionIndex, ordered.Count));
            ordered.Insert(targetIndex, sourceKey);

            _config.Launcher.FavoriteToolKeys = ordered;
            SaveConfig();
            RefreshLauncherContent();
        }

        private void RefreshLauncherPinnedDockButtons()
        {
            if (_launcherPinnedHost == null)
            {
                return;
            }

            _launcherPinnedHost.Children.Clear();
            _launcherPinnedButtons.Clear();
            var count = 0;
            foreach (var key in _config.Launcher.PinnedToolKeys)
            {
                var tool = FindLauncherTool(key);
                if (tool == null || IsLauncherToolRemoved(tool.Key))
                {
                    continue;
                }

                var button = CreateLauncherPinnedDockButton(tool);
                _launcherPinnedButtons.Add(button);
                _launcherPinnedHost.Children.Add(button);
                count++;
                if (count >= MaxLauncherPinnedDockItems)
                {
                    break;
                }
            }

            ApplyDockLayout();
        }

        private void RefreshLauncherRecentDockButtons()
        {
            if (_launcherRecentDockHost == null)
            {
                return;
            }

            _launcherRecentDockHost.Children.Clear();
            var count = 0;
            foreach (var key in _config.Launcher.RecentToolKeys)
            {
                var tool = FindLauncherTool(key);
                if (tool == null || IsLauncherToolRemoved(tool.Key))
                {
                    continue;
                }

                _launcherRecentDockHost.Children.Add(CreateLauncherRecentDockButton(tool));
                count++;
                if (count >= MaxLauncherRecentDockItems)
                {
                    break;
                }
            }

            ApplyDockLayout();
        }

        private Button CreateLauncherPinnedDockButton(LauncherTool tool)
        {
            var button = new Button
            {
                Width = DockButtonSize,
                Height = DockButtonSize,
                Padding = new Thickness(0),
                Margin = new Thickness(0),
                Content = CreateBrandMenuIcon(tool.IconKind, DockPalette.IconColor(_isLightTheme)),
                ToolTip = tool.Title,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreateToolbarQuickButtonTemplate();
            button.Click += (sender, args) => LaunchTool(tool);
            return button;
        }

        private Button CreateLauncherRecentDockButton(LauncherTool tool)
        {
            var button = CreateLauncherPinnedDockButton(tool);
            button.ToolTip = tool.Title;
            return button;
        }

        private void PositionLauncherWindow()
        {
            if (_launcherWindow == null)
            {
                return;
            }

            CenterFloatingWindow(_launcherWindow);
        }

        private void OnLauncherClosing(object? sender, CancelEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            _logger.Info("Addon launcher panel close allowed; host owner is shutting down.");
        }

        private void OnLauncherDeactivated(object? sender, EventArgs e)
        {
            if (_disposed || _launcherWindow == null || !_launcherWindow.IsVisible)
            {
                return;
            }

            if (_launcherContextMenuOpen || _launcherDragPreviewPopup?.IsOpen == true || IsAnyLauncherContextMenuOpen(_launcherWindow))
            {
                return;
            }

            _launcherWindow.Hide();
            UpdateDockActiveState();
        }

        private static bool IsAnyLauncherContextMenuOpen(DependencyObject root)
        {
            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var index = 0; index < count; index++)
            {
                var child = VisualTreeHelper.GetChild(root, index);
                if (child is FrameworkElement element && element.ContextMenu?.IsOpen == true)
                {
                    return true;
                }

                if (IsAnyLauncherContextMenuOpen(child))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsLauncherPinned(string key)
        {
            return _config.Launcher.PinnedToolKeys.Contains(key);
        }

        private bool IsLauncherFavorite(string key)
        {
            return _config.Launcher.FavoriteToolKeys.Contains(key);
        }

        private bool IsLauncherToolRemoved(string key)
        {
            return _config.Launcher.RemovedToolKeys.Contains(key);
        }

        private LauncherTool? FindLauncherTool(string key)
        {
            foreach (var tool in _launcherTools)
            {
                if (string.Equals(tool.Key, key, StringComparison.Ordinal))
                {
                    return tool;
                }
            }

            return null;
        }

        private List<LauncherTool> GetOrderedLauncherTools()
        {
            var result = new List<LauncherTool>();
            foreach (var key in GetOrderedLauncherToolKeys())
            {
                var tool = FindLauncherTool(key);
                if (tool != null)
                {
                    result.Add(tool);
                }
            }

            return result;
        }

        private List<string> GetOrderedLauncherToolKeys()
        {
            var ordered = new List<string>();
            foreach (var key in _config.Launcher.ToolOrder)
            {
                if (FindLauncherTool(key) != null && !ordered.Contains(key))
                {
                    ordered.Add(key);
                }
            }

            foreach (var tool in _launcherTools)
            {
                if (!ordered.Contains(tool.Key))
                {
                    ordered.Add(tool.Key);
                }
            }

            return ordered;
        }

        private void SaveConfig()
        {
            _config.Normalize();
            _configStore.Save(_config);
            NativeToolCommandExecutor.UpdateAiModelsConfig(_config.AiModels);
        }

        private static void AddUniqueFirst(List<string> list, string key, int max)
        {
            list.Remove(key);
            list.Insert(0, key);
            while (list.Count > max)
            {
                list.RemoveAt(list.Count - 1);
            }
        }

        private static List<LauncherTool> CreateLauncherTools()
        {
            return new List<LauncherTool>
            {
                new LauncherTool(NativeToolWindowManager.ConvertText, "批量转曲", NativeToolWindowManager.ConvertText, BrandMenuIconKind.Wand),
                new LauncherTool(NativeToolWindowManager.CenterObjects, "一键居中", NativeToolWindowManager.CenterObjects, BrandMenuIconKind.Center),
                new LauncherTool(NativeToolWindowManager.CleanupRedundant, "冗余清理", NativeToolWindowManager.CleanupRedundant, BrandMenuIconKind.Cleanup),
                new LauncherTool(NativeToolWindowManager.NormalizeSize, "尺寸规整", NativeToolWindowManager.NormalizeSize, BrandMenuIconKind.Ruler),
                new LauncherTool(NativeToolWindowManager.BatchExport, "批量导出", NativeToolWindowManager.BatchExport, BrandMenuIconKind.Export),
                new LauncherTool(NativeToolWindowManager.BatchLayout, "批量排版", NativeToolWindowManager.BatchLayout, BrandMenuIconKind.Layout),
                new LauncherTool(NativeToolWindowManager.BannerBatchMaker, "横幅批量制作器", NativeToolWindowManager.BannerBatchMaker, BrandMenuIconKind.Layout),
                new LauncherTool(NativeToolWindowManager.FontManagement, "字体助手", NativeToolWindowManager.FontManagement, BrandMenuIconKind.Font),
                new LauncherTool(NativeToolWindowManager.BatchReplaceFont, "批量替换字体", NativeToolWindowManager.BatchReplaceFont, BrandMenuIconKind.Font),
                new LauncherTool(NativeToolWindowManager.SmartTranslate, "AI 智能文字识别", NativeToolWindowManager.SmartTranslate, BrandMenuIconKind.Wand),
                new LauncherTool(NativeToolWindowManager.Account, "我的账号", NativeToolWindowManager.Account, BrandMenuIconKind.User)
            };
        }

        private Popup CreateBrandPopup()
        {
            var popup = new Popup
            {
                PlacementTarget = _brandButton,
                Placement = PlacementMode.Top,
                AllowsTransparency = true,
                StaysOpen = false,
                PopupAnimation = PopupAnimation.Fade,
                VerticalOffset = -8
            };
            popup.Closed += (sender, args) => UpdateDockActiveState();

            var frame = new Border
            {
                Width = 300,
                Padding = new Thickness(10),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 22,
                    ShadowDepth = 8,
                    Opacity = 0.18,
                    Color = Colors.Black
                }
            };
            _brandPopupFrame = frame;

            var stack = new StackPanel();
            stack.Children.Add(CreateBrandUserInfo());
            stack.Children.Add(CreateBrandSeparator());
            stack.Children.Add(CreateToolbarQuickSection());
            stack.Children.Add(CreateBrandSeparator());
            stack.Children.Add(CreateBrandMenuItem("打开主面板", BrandMenuIconKind.User, () => OpenBrandPanel(BrandPanelSection.UserCenter)));
            frame.Child = stack;
            popup.Child = frame;
            ApplyBrandPopupTheme();
            return popup;
        }

        private void ApplyBrandPopupPlacement()
        {
            if (_brandPopup == null)
            {
                return;
            }

            _brandPopup.HorizontalOffset = 0;
            _brandPopup.VerticalOffset = 0;
            switch (_dockAutoHideEdge)
            {
                case DockAutoHideEdge.Left:
                    _brandPopup.Placement = PlacementMode.Right;
                    _brandPopup.HorizontalOffset = 8;
                    break;
                case DockAutoHideEdge.Right:
                    _brandPopup.Placement = PlacementMode.Left;
                    _brandPopup.HorizontalOffset = -8;
                    break;
                case DockAutoHideEdge.Top:
                    _brandPopup.Placement = PlacementMode.Bottom;
                    _brandPopup.VerticalOffset = 8;
                    break;
                default:
                    _brandPopup.Placement = PlacementMode.Top;
                    _brandPopup.VerticalOffset = -8;
                    break;
            }
        }

        private void OpenBrandPanel(BrandPanelSection section)
        {
            CloseBrandPopup();
            _brandActiveSection = section;
            var window = EnsureBrandPanelWindow();
            if (!window.IsVisible)
            {
                PositionBrandPanelWindow(window);
                window.Show();
            }

            RefreshBrandSidebarButtons();
            RefreshBrandPanelContent();
            KeepAboveCorel(window);
            _logger.Info("Addon split floating brand center opened: " + section);
        }

        private Window EnsureBrandPanelWindow()
        {
            if (_brandPanelWindow != null)
            {
                return _brandPanelWindow;
            }

            var window = new Window
            {
                Title = "墨鱼 for CDR 主面板",
                Width = GetBrandPanelWindowWidth(),
                Height = BrandMainPanelHeight,
                MinWidth = BrandMainPanelDetailWidth,
                MinHeight = BrandMainPanelHeight,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = false
            };
            window.Content = CreateBrandPanelWindowContent(window);
            window.Closing += OnBrandPanelClosing;
            window.PreviewMouseDown += OnBrandPanelPreviewMouseDown;
            window.PreviewMouseLeftButtonDown += (sender, args) =>
            {
                var point = args.GetPosition(window);
                if (point.Y <= BrandMainPanelTopDragHeight)
                {
                    TryDragBrandPanelFromTopArea(window, args);
                }
            };
            window.SourceInitialized += (sender, args) => ApplyRoundedWindowRegion(window, 8);
            window.SizeChanged += (sender, args) => ApplyRoundedWindowRegion(window, 8);
            TryAttachToCorelOwner(window);
            _brandPanelWindow = window;
            ApplyBrandPanelLayoutMode(false);
            return window;
        }

        private Border CreateBrandPanelWindowContent(Window owner)
        {
            var frame = new Border
            {
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                ClipToBounds = true,
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 22,
                    ShadowDepth = 8,
                    Opacity = 0.18,
                    Color = Colors.Black
                }
            };
            _brandPanelFrame = frame;

            var layout = new Grid
            {
                Background = Brushes.Transparent
            };
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(58) });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.PreviewMouseLeftButtonDown += (sender, args) =>
            {
                var point = args.GetPosition(layout);
                if (point.Y <= BrandMainPanelTopDragHeight)
                {
                    TryDragBrandPanelFromTopArea(owner, args);
                }
            };
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var topBar = CreateBrandMainTopBar(owner);
            Grid.SetRow(topBar, 0);
            Grid.SetColumnSpan(topBar, 2);
            Panel.SetZIndex(topBar, 10);
            layout.Children.Add(topBar);

            _brandBodyLayer = new Grid();
            Grid.SetRow(_brandBodyLayer, 1);
            Grid.SetColumnSpan(_brandBodyLayer, 2);
            layout.Children.Add(_brandBodyLayer);

            var body = new Grid
            {
                Background = Brushes.Transparent
            };
            _brandSidebarColumn = new ColumnDefinition
            {
                Width = new GridLength(BrandMiddleColumnWidth)
            };
            _brandMiddleColumn = new ColumnDefinition { Width = new GridLength(0) };
            body.ColumnDefinitions.Add(_brandSidebarColumn);
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var sidebar = CreateBrandMiddlePane();
            Grid.SetColumn(sidebar, 0);
            body.Children.Add(sidebar);

            var content = CreateBrandContentHost(owner);
            Grid.SetColumn(content, 1);
            body.Children.Add(content);
            _brandBodyLayer.Children.Add(body);

            frame.Child = layout;
            return frame;
        }

        private UIElement CreateBrandMainTopBar(Window owner)
        {
            var grid = new Grid
            {
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 0, 0, 0)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var left = new Grid
            {
                Margin = new Thickness(14, 10, 0, 8),
                VerticalAlignment = VerticalAlignment.Center
            };
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            left.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });

            var logo = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(15),
                Background = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Child = new TextBlock
                {
                    Text = "企",
                    Foreground = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                    FontSize = 14,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(logo, 0);
            left.Children.Add(logo);

            var search = CreateBrandSearchBox();
            Grid.SetColumn(search, 1);
            left.Children.Add(search);
            Grid.SetColumn(left, 0);
            grid.Children.Add(left);

            var controls = CreateBrandPanelWindowControls();
            Grid.SetColumn(controls, 1);
            grid.Children.Add(controls);

            var line = new Border
            {
                Height = 1,
                Background = new SolidColorBrush(DockPalette.BrandTitleSelectorLine(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            Grid.SetColumnSpan(line, 2);
            grid.Children.Add(line);
            return grid;
        }

        private UIElement CreateBrandSearchBox()
        {
            var frame = new Border
            {
                Height = 36,
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Margin = new Thickness(10, 0, 0, 0)
            };
            var grid = new Grid { Margin = new Thickness(12, 0, 12, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var icon = CreateBrandMenuIcon(BrandMenuIconKind.Search, DockPalette.SecondaryText(_isLightTheme));
            icon.Width = 15;
            icon.Height = 15;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            _brandSearchBox = new TextBox
            {
                Text = _brandSearchQuery,
                FontSize = 13,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center,
                CaretBrush = new SolidColorBrush(DockPalette.ActiveIcon),
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.IBeam
            };
            _brandSearchBox.Template = CreateLauncherSearchTextBoxTemplate("搜索插件应用...", 13);
            _brandSearchBox.TextChanged += (sender, args) =>
            {
                var nextQuery = _brandSearchBox.Text == null ? string.Empty : _brandSearchBox.Text.Trim();
                if (string.Equals(_brandSearchQuery, nextQuery, StringComparison.Ordinal))
                {
                    return;
                }

                _brandSearchQuery = nextQuery;
                _brandMainModule = BrandMainModule.AppCenter;
                _brandSelectedToolKey = null;
                _brandSelectedCategoryTitle = null;
                RefreshBrandPanelContent();
            };
            Grid.SetColumn(_brandSearchBox, 1);
            grid.Children.Add(_brandSearchBox);
            frame.Child = grid;
            return frame;
        }

        private string GetBrandSearchQuery()
        {
            return string.IsNullOrWhiteSpace(_brandSearchQuery) ? string.Empty : _brandSearchQuery.Trim();
        }

        private static bool BrandTextMatches(string text, string query)
        {
            return string.IsNullOrWhiteSpace(query)
                || (!string.IsNullOrWhiteSpace(text)
                    && text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private bool BrandLauncherToolMatches(LauncherTool tool, string query)
        {
            return string.IsNullOrWhiteSpace(query)
                || BrandTextMatches(tool.Title, query)
                || BrandTextMatches(tool.Key, query)
                || BrandTextMatches(tool.NativeToolKey, query);
        }

        private static bool BrandToolCardMatches(BrandToolCard card, string query)
        {
            return string.IsNullOrWhiteSpace(query)
                || BrandTextMatches(card.Title, query)
                || BrandTextMatches(card.Description, query)
                || BrandTextMatches(card.ActionText, query);
        }

        private static bool BrandCategoryMatches(Tuple<string, string, BrandMenuIconKind> category, string query)
        {
            return string.IsNullOrWhiteSpace(query)
                || BrandTextMatches(category.Item1, query)
                || BrandTextMatches(category.Item2, query);
        }

        private static BrandToolCard[] CreateBrandFeaturedToolCards()
        {
            return new[]
            {
                new BrandToolCard("AI抠图", "本地模型智能抠图", BrandMenuIconKind.Wand, "试用"),
                new BrandToolCard("呼哈发票打印助手", "专业发票打印工具", BrandMenuIconKind.Export, "获取"),
                new BrandToolCard("鹅的笔记", "轻量记录与素材整理", BrandMenuIconKind.Edit, "订阅"),
                new BrandToolCard("卡片笔记", "专注图文卡片整理", BrandMenuIconKind.Asset, "试用"),
                new BrandToolCard("影视4K", "图像增强与清晰化", BrandMenuIconKind.View, "获取"),
                new BrandToolCard("混沌规划器", "任务与流程规划", BrandMenuIconKind.Layout, "订阅")
            };
        }

        private static Tuple<string, string, BrandMenuIconKind>[] CreateBrandRankingCategories()
        {
            return new[]
            {
                Tuple.Create("必备功能", "高频工具优先推荐", BrandMenuIconKind.Favorite),
                Tuple.Create("最受欢迎", "用户使用量排行", BrandMenuIconKind.Top),
                Tuple.Create("最新上架", "近期新增功能", BrandMenuIconKind.Launcher),
                Tuple.Create("最近更新", "持续维护升级", BrandMenuIconKind.Cleanup)
            };
        }

        private static Tuple<string, string, BrandMenuIconKind>[] CreateBrandExploreCategories()
        {
            return new[]
            {
                Tuple.Create("创意设计", "灵感与版式增强", BrandMenuIconKind.Wand),
                Tuple.Create("批量处理", "重复任务自动化", BrandMenuIconKind.Group),
                Tuple.Create("文本处理", "文字整理与排版", BrandMenuIconKind.Edit),
                Tuple.Create("图形处理", "图形对象辅助", BrandMenuIconKind.Ruler),
                Tuple.Create("文档处理", "页面与文档工具", BrandMenuIconKind.Asset),
                Tuple.Create("广告加工", "广告制作流程", BrandMenuIconKind.Market),
                Tuple.Create("导入导出", "文件输入与输出", BrandMenuIconKind.Export),
                Tuple.Create("智能工具", "AI 辅助能力", BrandMenuIconKind.Wand)
            };
        }

        private static BrandToolCard[] CreateBrandCategoryToolCards()
        {
            return new[]
            {
                new BrandToolCard("批量导出", "多格式图片与页面导出", BrandMenuIconKind.Export, "启动"),
                new BrandToolCard("批量排版", "数据驱动批量生成版面", BrandMenuIconKind.Layout, "启动"),
                new BrandToolCard("批量转曲", "文字轮廓形状智能转曲", BrandMenuIconKind.Wand, "启动"),
                new BrandToolCard("批量替换字体", "批量替换文档已用字体", BrandMenuIconKind.Font, "启动"),
                new BrandToolCard("尺寸规整", "统一对象尺寸与比例", BrandMenuIconKind.Ruler, "获取"),
                new BrandToolCard("冗余清理", "清理重复与空对象", BrandMenuIconKind.Cleanup, "试用"),
                new BrandToolCard("一键居中", "快速页面或选区居中", BrandMenuIconKind.Center, "获取")
            };
        }

        private UIElement CreateBrandSidebar()
        {
            _brandSidebarButtons.Clear();
            var frame = new Border
            {
                Padding = new Thickness(10, 24, 10, 14),
                Background = new SolidColorBrush(DockPalette.BrandSidebarBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.BrandSidebarBorder(_isLightTheme)),
                BorderThickness = new Thickness(0, 0, 1, 0),
                CornerRadius = new CornerRadius(8, 0, 0, 8)
            };
            _brandSidebarFrame = frame;
            frame.Child = CreateBrandLeftPaneContent();
            return frame;
        }

        private UIElement CreateBrandLeftPaneContent()
        {
            _brandMiddleButtons.Clear();
            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var list = new StackPanel();
            if (_brandMainModule == BrandMainModule.AppCenter)
            {
                var query = GetBrandSearchQuery();
                var matchedTools = new List<LauncherTool>();
                foreach (var tool in _launcherTools)
                {
                    if (BrandLauncherToolMatches(tool, query))
                    {
                        matchedTools.Add(tool);
                    }
                }

                list.Children.Add(CreateBrandMiddleHeader(
                    string.IsNullOrWhiteSpace(query) ? "已安装插件应用 (10)" : "搜索结果 (" + matchedTools.Count + ")",
                    "···"));
                foreach (var tool in matchedTools)
                {
                    list.Children.Add(CreateBrandAppToolButton(tool));
                }

                if (matchedTools.Count == 0)
                {
                    list.Children.Add(CreateBrandEmptyHint("没有匹配的插件应用"));
                }
            }
            else
            {
                list.Children.Add(CreateBrandMiddleTitle("个人中心"));
                list.Children.Add(CreateBrandPersonalButton(BrandPersonalPage.Account, "我的账号", BrandMenuIconKind.User));
                list.Children.Add(CreateBrandPersonalButton(BrandPersonalPage.Data, "我的数据", BrandMenuIconKind.Asset));
                list.Children.Add(CreateBrandPersonalButton(BrandPersonalPage.Team, "团队空间", BrandMenuIconKind.Group));
                list.Children.Add(CreateBrandMiddleTitle("偏好设置", 28));
                list.Children.Add(CreateBrandPersonalButton(BrandPersonalPage.Settings, "设置", BrandMenuIconKind.Settings));
                list.Children.Add(CreateBrandPersonalButton(BrandPersonalPage.Agent, "AI Agent", BrandMenuIconKind.Wand));
                list.Children.Add(CreateBrandPersonalButton(BrandPersonalPage.Model, "AI 模型", BrandMenuIconKind.Layout));
            }

            var scroll = new ScrollViewer
            {
                Content = list,
                Focusable = false,
                FocusVisualStyle = null,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            Grid.SetRow(scroll, 0);
            Grid.SetRowSpan(scroll, 2);
            grid.Children.Add(scroll);

            var bottom = new StackPanel();
            bottom.Children.Add(_brandMainModule == BrandMainModule.AppCenter
                ? CreateBrandModuleSwitchCard(BrandMainModule.PersonalCenter)
                : CreateBrandModuleSwitchCard(BrandMainModule.AppCenter));
            Grid.SetRow(bottom, 2);
            grid.Children.Add(bottom);

            return grid;
        }

        private UIElement CreateBrandMiddlePane()
        {
            _brandMiddleButtons.Clear();
            var frame = new Border
            {
                Padding = new Thickness(10, 18, 10, 14),
                Background = new SolidColorBrush(DockPalette.BrandSidebarBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.BrandSidebarBorder(_isLightTheme)),
                BorderThickness = new Thickness(0, 0, 1, 0),
                CornerRadius = new CornerRadius(0, 0, 0, 8)
            };
            _brandSidebarFrame = frame;
            frame.Child = CreateBrandLeftPaneContent();
            return frame;
        }

        private UIElement CreateBrandMiddleHeader(string title, string action)
        {
            var grid = new Grid
            {
                MinHeight = 28,
                Margin = new Thickness(8, 0, 8, 10)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            });
            var more = new TextBlock
            {
                Text = action,
                FontSize = 15,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(more, 1);
            grid.Children.Add(more);
            return grid;
        }

        private UIElement CreateBrandMiddleTitle(string text, double topMargin = 0)
        {
            return new TextBlock
            {
                Text = text,
                Tag = "brand-secondary",
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                Margin = new Thickness(2, topMargin, 0, 10)
            };
        }

        private UIElement CreateBrandEmptyHint(string text)
        {
            return new TextBlock
            {
                Text = text,
                Tag = "brand-secondary",
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                Margin = new Thickness(8, 8, 8, 0),
                TextWrapping = TextWrapping.Wrap
            };
        }

        private Button CreateBrandMiddleButton(BrandPanelSection section)
        {
            var button = new Button
            {
                Height = 36,
                Margin = new Thickness(0, 0, 0, 6),
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null,
                Tag = section
            };
            button.Template = CreateBrandMenuButtonTemplate();
            button.Content = CreateBrandMiddleButtonContent(section, false, false);
            button.Click += (sender, args) => SelectBrandPanelSection(section);
            button.MouseEnter += (sender, args) => RefreshBrandMiddleButtonVisual(button);
            button.MouseLeave += (sender, args) => RefreshBrandMiddleButtonVisual(button);
            _brandMiddleButtons.Add(button);
            return button;
        }

        private Button CreateBrandAppToolButton(LauncherTool tool)
        {
            var button = CreateBrandLeftListButton();
            button.Tag = tool.Key;
            button.Content = CreateBrandLeftListButtonContent(tool.IconKind, tool.Title, tool.Key == _brandSelectedToolKey, null);
            button.Click += (sender, args) =>
            {
                _brandMainModule = BrandMainModule.AppCenter;
                _brandSelectedToolKey = tool.Key;
                _brandSelectedCategoryTitle = null;
                RefreshBrandPanelContent();
            };
            button.MouseEnter += (sender, args) => button.Background = new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme));
            button.MouseLeave += (sender, args) =>
            {
                button.Background = tool.Key == _brandSelectedToolKey
                    ? new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme))
                    : Brushes.Transparent;
            };
            return button;
        }

        private Button CreateBrandPersonalButton(BrandPersonalPage page, string text, BrandMenuIconKind iconKind)
        {
            var button = CreateBrandLeftListButton();
            button.Tag = page;
            button.Content = CreateBrandLeftListButtonContent(iconKind, text, page == _brandPersonalPage, null);
            button.Background = page == _brandPersonalPage
                ? new SolidColorBrush(DockPalette.ActiveIcon)
                : Brushes.Transparent;
            button.Click += (sender, args) =>
            {
                _brandMainModule = BrandMainModule.PersonalCenter;
                _brandPersonalPage = page;
                RefreshBrandPanelContent();
            };
            button.MouseEnter += (sender, args) =>
            {
                button.Background = page == _brandPersonalPage
                    ? new SolidColorBrush(DockPalette.ActiveIcon)
                    : new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme));
            };
            button.MouseLeave += (sender, args) =>
            {
                button.Background = page == _brandPersonalPage
                    ? new SolidColorBrush(DockPalette.ActiveIcon)
                    : Brushes.Transparent;
            };
            return button;
        }

        private Button CreateBrandLeftListButton()
        {
            var button = new Button
            {
                Height = 42,
                Margin = new Thickness(0, 0, 0, 4),
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreateBrandMenuButtonTemplate();
            return button;
        }

        private UIElement CreateBrandLeftListButtonContent(BrandMenuIconKind iconKind, string text, bool active, string? subtitle)
        {
            var grid = new Grid { Margin = new Thickness(10, 0, 8, 0) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var iconColor = active ? Colors.White : DockPalette.MenuIcon(_isLightTheme);
            var icon = CreateBrandMenuIcon(iconKind, iconColor);
            icon.Width = 20;
            icon.Height = 20;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock
            {
                Text = text,
                FontSize = 13,
                Foreground = new SolidColorBrush(active ? Colors.White : DockPalette.SecondaryText(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    FontSize = 11,
                    Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme)),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }

            Grid.SetColumn(stack, 1);
            grid.Children.Add(stack);
            return grid;
        }

        private UIElement CreateBrandModuleSwitchCard(BrandMainModule target)
        {
            return target == BrandMainModule.PersonalCenter
                ? CreateBrandPersonalModuleSwitchCard()
                : CreateBrandMarketModuleSwitchCard();
        }

        private UIElement CreateBrandMarketModuleSwitchCard()
        {
            var button = new Button
            {
                Height = 54,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreateBrandMenuButtonTemplate();
            button.Click += (sender, args) =>
            {
                _brandMainModule = BrandMainModule.AppCenter;
                _brandSelectedToolKey = null;
                _brandSelectedCategoryTitle = null;
                RefreshBrandPanelContent();
            };
            button.Content = CreateBrandMarketModuleSwitchContent();
            return button;
        }

        private UIElement CreateBrandPersonalModuleSwitchCard()
        {
            var root = new Grid
            {
                Height = 58
            };

            var switchButton = new Button
            {
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            switchButton.Template = CreateBrandMenuButtonTemplate();
            switchButton.Click += (sender, args) =>
            {
                _brandMainModule = BrandMainModule.PersonalCenter;
                _brandSelectedToolKey = null;
                _brandSelectedCategoryTitle = null;
                RefreshBrandPanelContent();
            };
            switchButton.Content = CreateBrandPersonalModuleSwitchContent();
            root.Children.Add(switchButton);

            var actionButton = CreateBrandModuleActionPill(GetBrandProfileActionText(), ShowBrandProfileActionDialog);
            actionButton.HorizontalAlignment = HorizontalAlignment.Right;
            actionButton.VerticalAlignment = VerticalAlignment.Center;
            actionButton.Margin = new Thickness(0, 0, 4, 0);
            root.Children.Add(actionButton);
            return root;
        }

        private UIElement CreateBrandMarketModuleSwitchContent()
        {
            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var icon = CreateBrandMenuIcon(BrandMenuIconKind.Market, DockPalette.MenuIcon(_isLightTheme));
            icon.Width = 17;
            icon.Height = 17;
            icon.VerticalAlignment = VerticalAlignment.Center;
            stack.Children.Add(icon);
            stack.Children.Add(new TextBlock
            {
                Text = "功能市场",
                FontSize = 13,
                Margin = new Thickness(8, 0, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            });
            return stack;
        }

        private UIElement CreateBrandPersonalModuleSwitchContent()
        {
            var grid = new Grid
            {
                Margin = new Thickness(8, 0, 58, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var avatar = CreateBrandProfileAvatar(34, 26);
            avatar.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(avatar, 0);
            grid.Children.Add(avatar);

            var text = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            text.Children.Add(new TextBlock
            {
                Text = "个人中心",
                FontSize = 13,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            text.Children.Add(new TextBlock
            {
                Text = "免费版",
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            return grid;
        }

        private FrameworkElement CreateBrandProfileAvatar(double outerSize, double innerSize)
        {
            var root = new Grid
            {
                Width = outerSize + 6,
                Height = outerSize + 6,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            };
            var outer = new Border
            {
                Width = outerSize,
                Height = outerSize,
                CornerRadius = new CornerRadius(outerSize / 2),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Background = new LinearGradientBrush(
                    Color.FromRgb(7, 193, 96),
                    Color.FromRgb(22, 224, 154),
                    new Point(0, 0),
                    new Point(1, 1))
            };
            var inner = new Border
            {
                Width = innerSize,
                Height = innerSize,
                CornerRadius = new CornerRadius(innerSize / 2),
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = GetBrandAvatarText(),
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(DockPalette.ActiveIcon),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            outer.Child = inner;
            root.Children.Add(outer);
            var badgeText = GetBrandProfileBadgeText();
            if (!string.IsNullOrWhiteSpace(badgeText))
            {
                var badge = CreateBrandProfileAvatarBadge(badgeText);
                badge.HorizontalAlignment = HorizontalAlignment.Right;
                badge.VerticalAlignment = VerticalAlignment.Top;
                root.Children.Add(badge);
            }

            return root;
        }

        private Border CreateBrandProfileAvatarBadge(string text)
        {
            var background = string.Equals(text, "更", StringComparison.Ordinal)
                ? DockPalette.Warning
                : DockPalette.ActiveIcon;
            return new Border
            {
                Width = 15,
                Height = 15,
                CornerRadius = new CornerRadius(7.5),
                Background = new SolidColorBrush(background),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderThickness = new Thickness(2),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 7,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextAlignment = TextAlignment.Center
                }
            };
        }

        private string GetBrandProfileBadgeText()
        {
            var actionText = GetBrandProfileActionText();
            if (string.Equals(actionText, "更新", StringComparison.Ordinal))
            {
                return "更";
            }

            return string.Equals(actionText, "升级", StringComparison.Ordinal) ? "升" : string.Empty;
        }

        private string GetBrandProfileActionText()
        {
            return "升级";
        }

        private Button CreateBrandModuleActionPill(string text, Action action)
        {
            var button = new Button
            {
                Content = text,
                Height = 26,
                MinWidth = 44,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 12,
                Background = new SolidColorBrush(DockPalette.ActiveIcon),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = Brushes.White,
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreatePillButtonTemplate(13);
            button.Click += (sender, args) =>
            {
                args.Handled = true;
                action();
            };
            return button;
        }

        private void ShowBrandProfileActionDialog()
        {
            if (string.Equals(GetBrandProfileActionText(), "更新", StringComparison.Ordinal))
            {
                ShowBrandSimpleDialog(
                    "版本更新",
                    "检测到可用更新后，这里会展示版本亮点、更新内容和一键更新入口。",
                    "知道了");
                return;
            }

            ShowBrandSimpleDialog(
                "升级会员",
                "升级后可解锁更多云端同步、插件应用和自动更新能力。当前先保留升级入口，后续接入正式会员页。",
                "知道了");
        }

        private void ShowBrandSimpleDialog(string title, string description, string primaryText)
        {
            var dialog = new Window
            {
                Width = 320,
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = _brandPanelWindow == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
                Owner = _brandPanelWindow,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                AllowsTransparency = true,
                Background = Brushes.Transparent
            };

            var frame = new Border
            {
                Padding = new Thickness(18),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 22,
                    ShadowDepth = 8,
                    Opacity = 0.18,
                    Color = Colors.Black
                }
            };

            var stack = new StackPanel();
            frame.Child = stack;
            stack.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
            });
            stack.Children.Add(new TextBlock
            {
                Text = description,
                FontSize = 12,
                Margin = new Thickness(0, 10, 0, 0),
                LineHeight = 20,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme))
            });

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0)
            };
            var close = CreateLauncherDialogButton(primaryText, true);
            close.Click += (sender, args) => dialog.DialogResult = true;
            actions.Children.Add(close);
            stack.Children.Add(actions);

            dialog.Content = frame;
            frame.MouseLeftButtonDown += (sender, args) =>
            {
                if (args.ButtonState == MouseButtonState.Pressed)
                {
                    dialog.DragMove();
                }
            };
            dialog.ShowDialog();
        }

        private UIElement CreateBrandMiddleButtonContent(BrandPanelSection section, bool active, bool hovering)
        {
            var grid = new Grid
            {
                Margin = new Thickness(12, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var iconColor = active
                ? DockPalette.ActiveIcon
                : hovering
                    ? DockPalette.Text(_isLightTheme)
                    : DockPalette.MenuIcon(_isLightTheme);
            var icon = CreateBrandMenuIcon(GetBrandPanelIcon(section), iconColor);
            icon.Width = 16;
            icon.Height = 16;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var label = new TextBlock
            {
                Text = GetBrandPanelTitle(section),
                Tag = active ? "brand-primary" : "brand-secondary",
                FontSize = 13,
                Foreground = new SolidColorBrush(active ? DockPalette.Text(_isLightTheme) : DockPalette.SecondaryText(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);
            return grid;
        }

        private Button CreateBrandSidebarButton(BrandPanelSection section, string text, BrandMenuIconKind iconKind)
        {
            var button = new Button
            {
                Height = 42,
                Margin = new Thickness(0, 0, 0, 6),
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null,
                Tag = section,
                ToolTip = text
            };
            button.Template = CreateBrandSidebarButtonTemplate();
            button.Content = CreateBrandSidebarButtonContent(text, iconKind, DockPalette.MenuIcon(_isLightTheme), false);
            button.Click += (sender, args) => SelectBrandPanelSection(section);
            button.MouseEnter += (sender, args) => RefreshBrandSidebarButtonVisual(button);
            button.MouseLeave += (sender, args) => RefreshBrandSidebarButtonVisual(button);
            _brandSidebarButtons.Add(button);
            return button;
        }

        private UIElement CreateBrandSidebarButtonContent(string text, BrandMenuIconKind iconKind, Color color, bool filledStyle)
        {
            var iconOnly = CreateBrandSidebarIcon(iconKind, color, filledStyle);
            iconOnly.Width = 24;
            iconOnly.Height = 24;
            iconOnly.HorizontalAlignment = HorizontalAlignment.Center;
            iconOnly.VerticalAlignment = VerticalAlignment.Center;
            return iconOnly;
        }

        private UIElement CreateBrandContentHost(Window owner)
        {
            var frame = new Border
            {
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(0, 0, 8, 0)
            };
            _brandContentFrame = frame;
            _brandContentInsetFrame = new Border
            {
                Padding = new Thickness(24, 18, 24, 22)
            };
            _brandContentHost = new StackPanel();
            _brandContentInsetFrame.Child = _brandContentHost;
            _brandContentLayer = new Grid();
            _brandContentLayer.Children.Add(new ScrollViewer
            {
                Content = _brandContentInsetFrame,
                Focusable = false,
                FocusVisualStyle = null,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            });
            frame.Child = _brandContentLayer;
            RefreshBrandPanelContent();
            return frame;
        }

        private void SelectBrandPanelSection(BrandPanelSection section)
        {
            CloseBrandPanelSectionPopup();
            _brandActiveSection = section;
            RefreshBrandSidebarButtons();
            RefreshBrandMiddleButtons();
            RefreshBrandPanelContent();
        }

        private void SelectBrandPanelSectionFromPopup(BrandPanelSection section)
        {
            if (_brandPanelSectionPopupSelecting)
            {
                return;
            }

            _brandPanelSectionPopupSelecting = true;
            CloseBrandPanelSectionPopup();
            var dispatcher = _brandPanelWindow?.Dispatcher ?? System.Windows.Application.Current?.Dispatcher;
            if (dispatcher == null)
            {
                SelectBrandPanelSection(section);
                _brandPanelSectionPopupSelecting = false;
                return;
            }

            dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    SelectBrandPanelSection(section);
                }
                finally
                {
                    _brandPanelSectionPopupSelecting = false;
                }
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private double GetBrandSidebarWidth()
        {
            return BrandSidebarCollapsedWidth;
        }

        private double GetBrandPanelWindowWidth()
        {
            return _brandPanelLayoutMode == BrandPanelLayoutMode.DetailOnly
                ? BrandMainPanelDetailWidth
                : BrandMainPanelFullWidth;
        }

        private bool IsBrandNavigationVisible()
        {
            return _brandPanelLayoutMode != BrandPanelLayoutMode.DetailOnly;
        }

        private bool IsBrandMiddlePaneVisible()
        {
            return _brandPanelLayoutMode != BrandPanelLayoutMode.DetailOnly;
        }

        private bool IsBrandDetailOnlyMode()
        {
            return _brandPanelLayoutMode == BrandPanelLayoutMode.DetailOnly;
        }

        private void RefreshBrandSidebarButtons()
        {
            foreach (var button in _brandSidebarButtons)
            {
                RefreshBrandSidebarButtonVisual(button);
            }
        }

        private void RefreshBrandMiddleButtons()
        {
            foreach (var button in _brandMiddleButtons)
            {
                RefreshBrandMiddleButtonVisual(button);
            }
        }

        private void RefreshBrandSidebarButtonVisual(Button button)
        {
            if (!(button.Tag is BrandPanelSection section))
            {
                return;
            }

            var active = section == _brandActiveSection;
            var hovering = button.IsMouseOver;
            button.Padding = new Thickness(0);
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.Background = hovering
                ? new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme))
                : Brushes.Transparent;
            var iconKind = GetBrandPanelIcon(section);
            var iconColor = active
                ? DockPalette.ActiveIcon
                : hovering
                    ? DockPalette.Text(_isLightTheme)
                    : DockPalette.MenuIcon(_isLightTheme);
            button.Content = CreateBrandSidebarButtonContent(
                Convert.ToString(button.ToolTip) ?? string.Empty,
                iconKind,
                iconColor,
                false);
        }

        private void RefreshBrandMiddleButtonVisual(Button button)
        {
            if (!(button.Tag is BrandPanelSection section))
            {
                return;
            }

            var active = section == _brandActiveSection;
            var hovering = button.IsMouseOver;
            button.Background = active || hovering
                ? new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme))
                : Brushes.Transparent;
            button.Content = CreateBrandMiddleButtonContent(section, active, hovering);
        }

        private void RefreshBrandPanelContent()
        {
            if (_brandContentHost == null)
            {
                return;
            }

            StopBrandHeroAutoTimer();
            CloseBrandPanelSectionPopup();
            _brandPanelTitleSelectorRoot = null;
            _brandContentHost.Children.Clear();
            if (_brandSidebarFrame != null)
            {
                _brandSidebarFrame.Child = CreateBrandLeftPaneContent();
            }
            if (_brandMainModule == BrandMainModule.AppCenter)
            {
                CreateBrandAppCenterContent(_brandContentHost);
            }
            else
            {
                CreateBrandPersonalCenterContent(_brandContentHost);
            }

            UpdateBrandAiModelDrawerLayer();
            ApplyBrandSidebarCollapsedState();
        }

        private void UpdateBrandAiModelDrawerLayer()
        {
            // AI model editing now uses a modal popup window instead of an inline drawer layer.
        }

        private void CreateBrandAppCenterContent(StackPanel host)
        {
            var query = GetBrandSearchQuery();
            var selectedToolKey = _brandSelectedToolKey;
            if (string.IsNullOrWhiteSpace(query) && !string.IsNullOrWhiteSpace(selectedToolKey))
            {
                var tool = FindLauncherTool(selectedToolKey!);
                if (tool != null)
                {
                    host.Children.Add(CreateBrandToolDetailView(tool));
                    return;
                }
            }

            var selectedCategoryTitle = _brandSelectedCategoryTitle;
            if (string.IsNullOrWhiteSpace(query) && !string.IsNullOrWhiteSpace(selectedCategoryTitle))
            {
                host.Children.Add(CreateBrandCategoryView(selectedCategoryTitle!));
                return;
            }

            var featuredCards = CreateBrandFeaturedToolCards();
            var rankingCategories = CreateBrandRankingCategories();
            var exploreCategories = CreateBrandExploreCategories();
            if (!string.IsNullOrWhiteSpace(query))
            {
                CreateBrandSearchResultsContent(host, query, featuredCards, rankingCategories, exploreCategories);
                return;
            }

            host.Children.Add(CreateBrandHeroSlides());
            host.Children.Add(CreateBrandSectionHeader("精选", "换一批", null));
            host.Children.Add(CreateBrandToolGrid(featuredCards));
            host.Children.Add(CreateBrandSectionHeader("排行榜", null, null));
            host.Children.Add(CreateBrandCategoryGrid(rankingCategories));
            host.Children.Add(CreateBrandSectionHeader("开始探索", null, null));
            host.Children.Add(CreateBrandCategoryGrid(exploreCategories));
        }

        private void CreateBrandSearchResultsContent(
            StackPanel host,
            string query,
            BrandToolCard[] featuredCards,
            Tuple<string, string, BrandMenuIconKind>[] rankingCategories,
            Tuple<string, string, BrandMenuIconKind>[] exploreCategories)
        {
            var installedCards = new List<BrandToolCard>();
            foreach (var tool in _launcherTools)
            {
                if (BrandLauncherToolMatches(tool, query))
                {
                    installedCards.Add(new BrandToolCard(tool.Title, "已安装插件应用", tool.IconKind, "启动"));
                }
            }

            var matchedFeatured = new List<BrandToolCard>();
            foreach (var card in featuredCards)
            {
                if (BrandToolCardMatches(card, query))
                {
                    matchedFeatured.Add(card);
                }
            }

            var matchedCategories = new List<Tuple<string, string, BrandMenuIconKind>>();
            foreach (var category in rankingCategories)
            {
                if (BrandCategoryMatches(category, query))
                {
                    matchedCategories.Add(category);
                }
            }

            foreach (var category in exploreCategories)
            {
                if (BrandCategoryMatches(category, query))
                {
                    matchedCategories.Add(category);
                }
            }

            var hasResults = installedCards.Count > 0 || matchedFeatured.Count > 0 || matchedCategories.Count > 0;
            host.Children.Add(CreateBrandSectionHeader("搜索结果", null, null));
            if (installedCards.Count > 0)
            {
                host.Children.Add(CreateBrandSubSectionTitle("已安装"));
                host.Children.Add(CreateBrandToolGrid(installedCards));
            }

            if (matchedFeatured.Count > 0)
            {
                host.Children.Add(CreateBrandSubSectionTitle("市场精选"));
                host.Children.Add(CreateBrandToolGrid(matchedFeatured));
            }

            if (matchedCategories.Count > 0)
            {
                host.Children.Add(CreateBrandSubSectionTitle("分类入口"));
                host.Children.Add(CreateBrandCategoryGrid(matchedCategories));
            }

            if (!hasResults)
            {
                host.Children.Add(CreateBrandSearchEmptyPanel(query));
            }
        }

        private UIElement CreateBrandHeroSlides()
        {
            var groups = CreateBrandHeroSlideGroups();
            var pages = CreateBrandHeroSlidePages(groups);
            _brandHeroPages = pages;
            var pageCount = pages.Length;
            if (_brandHeroSlideIndex < 0 || _brandHeroSlideIndex >= pageCount)
            {
                _brandHeroSlideIndex = 0;
            }

            EnsureBrandHeroAutoTimer();
            var root = new Grid
            {
                Margin = new Thickness(0, 0, 0, 18),
                Height = 120,
                HorizontalAlignment = HorizontalAlignment.Left,
                ClipToBounds = true,
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            var slideTransform = new TranslateTransform();
            _brandHeroTrackTransform = slideTransform;
            var pageHost = new Canvas
            {
                Height = 120,
                ClipToBounds = false,
                RenderTransform = slideTransform
            };
            _brandHeroPageHost = pageHost;
            RefreshBrandHeroVisiblePage();

            root.Children.Add(pageHost);
            root.Loaded += (sender, args) =>
            {
                UpdateBrandHeroTrackLayout(root, pageHost, false);
                root.Dispatcher.BeginInvoke(new Action(() => UpdateBrandHeroTrackLayout(root, pageHost, false)), System.Windows.Threading.DispatcherPriority.Loaded);
            };
            root.SizeChanged += (sender, args) => UpdateBrandHeroTrackLayout(root, pageHost, false);
            root.MouseEnter += (sender, args) => StopBrandHeroAutoTimer();
            root.MouseLeave += (sender, args) => RestartBrandHeroAutoTimer();
            AttachBrandHeroDragHandlers(root, slideTransform);

            var dots = CreateBrandHeroDots(pageCount);
            root.Children.Add(dots);
            UpdateBrandHeroDotsVisual();
            return root;
        }

        private void RefreshBrandHeroVisiblePage()
        {
            if (_brandHeroPageHost == null || _brandHeroPages.Length == 0)
            {
                return;
            }

            _brandHeroPageHost.Children.Clear();
            var groups = CreateBrandHeroSlideGroups();
            for (var index = 0; index < groups.Length; index++)
            {
                _brandHeroPageHost.Children.Add(CreateBrandHeroTrackCard(groups[index], index, groups.Length));
            }
        }

        private UIElement CreateBrandHeroSlidePage(BrandHeroSlidePage page)
        {
            var grid = new Grid
            {
                Height = 120,
                ClipToBounds = true
            };
            for (var column = 0; column < BrandHeroCardsPerPage; column++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            for (var index = 0; index < page.Items.Length; index++)
            {
                var card = CreateBrandHeroSlideCard(page.Items[index], index);
                Grid.SetColumn(card, index);
                grid.Children.Add(card);
            }

            return grid;
        }

        private UIElement CreateBrandHeroSlideCard(BrandHeroSlideGroup group)
        {
            return CreateBrandHeroSlideCard(group, 0);
        }

        private UIElement CreateBrandHeroSlideCard(BrandHeroSlideGroup group, int indexInPage)
        {
            var border = new Border
            {
                Height = 120,
                CornerRadius = new CornerRadius(BrandHeroCardCornerRadius),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                ClipToBounds = true,
                Margin = GetBrandHeroCardMargin(indexInPage)
            };
            border.SizeChanged += (sender, args) => ApplyBrandHeroCardClip(border);
            var source = CreateBrandHeroImageSource(group.ImagePath);
            if (source != null)
            {
                border.Child = new Image
                {
                    Source = source,
                    Stretch = Stretch.UniformToFill,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    SnapsToDevicePixels = true
                };
            }

            return border;
        }

        private static void ApplyBrandHeroCardClip(Border border)
        {
            var width = border.ActualWidth;
            var height = border.ActualHeight;
            if (width <= 0 || height <= 0)
            {
                return;
            }

            border.Clip = new RectangleGeometry(
                new Rect(0, 0, width, height),
                BrandHeroCardCornerRadius,
                BrandHeroCardCornerRadius);
        }

        private UIElement CreateBrandHeroTrackCard(BrandHeroSlideGroup group, int index, int totalCount)
        {
            var card = CreateBrandHeroSlideCard(group, 0);
            if (card is FrameworkElement element)
            {
                element.Margin = index >= totalCount - 1
                    ? new Thickness(0)
                    : new Thickness(0, 0, BrandHeroCardGap, 0);
            }

            return card;
        }

        private static Thickness GetBrandHeroCardMargin(int indexInPage)
        {
            var halfGap = BrandHeroCardGap / 2;
            return indexInPage == 0
                ? new Thickness(0, 0, halfGap, 0)
                : new Thickness(halfGap, 0, 0, 0);
        }

        private ImageSource? CreateBrandHeroImageSource(string relativePath)
        {
            try
            {
                var path = ResolveBrandHeroAssetPath(relativePath);
                if (!System.IO.File.Exists(path))
                {
                    _logger.Warn("Brand hero image asset was not found: " + path);
                    return null;
                }

                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch (Exception ex)
            {
                _logger.Error("Brand hero image asset load failed: " + relativePath, ex);
                return null;
            }
        }

        internal static string ResolveBrandHeroAssetPath(
            string relativePath,
            string? assemblyDirectory = null,
            string? appBaseDirectory = null,
            Func<string, bool>? fileExists = null)
        {
            fileExists = fileExists ?? System.IO.File.Exists;
            assemblyDirectory = string.IsNullOrWhiteSpace(assemblyDirectory)
                ? System.IO.Path.GetDirectoryName(typeof(AddonDockPanelHost).Assembly.Location)
                : assemblyDirectory;
            appBaseDirectory = string.IsNullOrWhiteSpace(appBaseDirectory)
                ? AppDomain.CurrentDomain.BaseDirectory
                : appBaseDirectory;

            var assemblyCandidate = System.IO.Path.Combine(assemblyDirectory ?? string.Empty, relativePath);
            if (fileExists(assemblyCandidate))
            {
                return assemblyCandidate;
            }

            var appBaseCandidate = System.IO.Path.Combine(appBaseDirectory ?? string.Empty, relativePath);
            if (fileExists(appBaseCandidate))
            {
                return appBaseCandidate;
            }

            return assemblyCandidate;
        }

        private UIElement CreateBrandHeroDots(int count)
        {
            _brandHeroDotButtons.Clear();
            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, BrandHeroDotBottomOffset)
            };
            for (var index = 0; index < count; index++)
            {
                var active = index == _brandHeroSlideIndex;
                var dot = new Border
                {
                    Width = BrandHeroDotSize,
                    Height = BrandHeroDotSize,
                    CornerRadius = new CornerRadius(BrandHeroDotSize / 2),
                    Background = new SolidColorBrush(GetBrandHeroDotColor(active)),
                    Margin = new Thickness(0),
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = new ScaleTransform(1, 1)
                };
                var button = new Button
                {
                    Width = BrandHeroDotHitSize,
                    Height = BrandHeroDotHitSize,
                    Padding = new Thickness(0),
                    Background = Brushes.Transparent,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Content = dot,
                    Cursor = System.Windows.Input.Cursors.Arrow,
                    FocusVisualStyle = null,
                    Tag = index
                };
                button.Template = CreateCenteredTransparentButtonTemplate();
                button.Click += (sender, args) =>
                {
                    if (button.Tag is int target)
                    {
                        if (target == _brandHeroSlideIndex)
                        {
                            return;
                        }

                        _brandHeroSlideDirection = target > _brandHeroSlideIndex ? 1 : -1;
                        SetBrandHeroSlideIndex(target, true);
                        RestartBrandHeroAutoTimer();
                    }
                };
                _brandHeroDotButtons.Add(button);
                panel.Children.Add(button);
            }

            return panel;
        }

        private void UpdateBrandHeroTrackLayout(FrameworkElement root, FrameworkElement pageHost, bool animate)
        {
            var width = GetBrandHeroViewportWidth(root);
            if (width <= 0)
            {
                return;
            }

            root.Width = width;
            ApplyBrandHeroViewportClip(root);
            var cardWidth = Math.Max(1, (width - BrandHeroCardGap) / BrandHeroCardsPerPage);
            _brandHeroSlideWidth = cardWidth + BrandHeroCardGap;
            var childCount = 0;
            if (pageHost is Panel panel)
            {
                childCount = panel.Children.Count;
                for (var index = 0; index < panel.Children.Count; index++)
                {
                    var child = panel.Children[index];
                    if (child is FrameworkElement element)
                    {
                        element.Width = cardWidth;
                        element.Height = 120;
                        Canvas.SetLeft(element, index * _brandHeroSlideWidth);
                        Canvas.SetTop(element, 0);
                    }
                }
            }

            pageHost.Width = childCount <= 0
                ? width
                : childCount * cardWidth + Math.Max(0, childCount - 1) * BrandHeroCardGap;
            pageHost.Height = 120;
            AnimateBrandHeroTrackToCurrent(animate);
        }

        private static void ApplyBrandHeroViewportClip(FrameworkElement root)
        {
            var width = root.ActualWidth > 0 ? root.ActualWidth : root.Width;
            var height = root.ActualHeight > 0 ? root.ActualHeight : root.Height;
            if (width <= 0 || height <= 0)
            {
                return;
            }

            root.Clip = new RectangleGeometry(
                new Rect(0, 0, width, height),
                BrandHeroCardCornerRadius,
                BrandHeroCardCornerRadius);
        }

        private double GetBrandHeroViewportWidth(FrameworkElement root)
        {
            if (_brandContentFrame != null && _brandContentFrame.ActualWidth > 1)
            {
                var padding = _brandContentInsetFrame?.Padding ?? new Thickness(24, 18, 24, 22);
                var width = _brandContentFrame.ActualWidth - padding.Left - padding.Right;
                if (width > 1)
                {
                    return width;
                }
            }

            if (_brandPanelWindow != null)
            {
                var windowWidth = _brandPanelWindow.ActualWidth > 1
                    ? _brandPanelWindow.ActualWidth
                    : _brandPanelWindow.Width;
                var middleWidth = IsBrandMiddlePaneVisible() ? BrandMiddleColumnWidth : 0;
                var width = windowWidth - middleWidth - 48;
                if (width > 1)
                {
                    return width;
                }
            }

            return root.ActualWidth;
        }

        private void SetBrandHeroSlideIndex(int target, bool animate)
        {
            if (_brandHeroPages.Length == 0)
            {
                _brandHeroPages = CreateBrandHeroSlidePages(CreateBrandHeroSlideGroups());
            }

            var pageCount = _brandHeroPages.Length;
            if (pageCount == 0)
            {
                return;
            }

            var next = Math.Max(0, Math.Min(pageCount - 1, target));
            if (next == _brandHeroSlideIndex)
            {
                AnimateBrandHeroTrackToCurrent(true);
                return;
            }

            _brandHeroSlideDirection = next > _brandHeroSlideIndex ? 1 : -1;
            _brandHeroSlideIndex = next;
            AnimateBrandHeroTrackToCurrent(animate);
            UpdateBrandHeroDotsVisual();
        }

        private void AnimateBrandHeroTrackToCurrent(bool animate)
        {
            if (_brandHeroTrackTransform == null || _brandHeroSlideWidth <= 0)
            {
                return;
            }

            var target = GetBrandHeroTrackTargetX(_brandHeroSlideIndex);
            if (!animate)
            {
                _brandHeroTrackTransform.BeginAnimation(TranslateTransform.XProperty, null);
                _brandHeroTrackTransform.X = target;
                return;
            }

            _brandHeroTrackTransform.BeginAnimation(TranslateTransform.XProperty, null);
            _brandHeroTrackTransform.BeginAnimation(
                TranslateTransform.XProperty,
                new DoubleAnimation(target, TimeSpan.FromMilliseconds(300))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
        }

        private double GetBrandHeroTrackTargetX(int slideIndex)
        {
            return -Math.Max(0, slideIndex) * _brandHeroSlideWidth;
        }

        private double RubberBandBrandHeroDragX(double value)
        {
            var pageCount = _brandHeroPages.Length;
            if (pageCount <= 0 || _brandHeroSlideWidth <= 0)
            {
                return value;
            }

            var min = GetBrandHeroTrackTargetX(pageCount - 1);
            const double max = 0;
            const double resistance = 0.28;
            if (value > max)
            {
                return max + (value - max) * resistance;
            }

            if (value < min)
            {
                return min + (value - min) * resistance;
            }

            return value;
        }

        private void UpdateBrandHeroDotsVisual()
        {
            for (var index = 0; index < _brandHeroDotButtons.Count; index++)
            {
                var active = index == _brandHeroSlideIndex;
                if (_brandHeroDotButtons[index].Content is Border dot)
                {
                    dot.Background = new SolidColorBrush(active
                        ? GetBrandHeroDotColor(true)
                        : GetBrandHeroDotColor(false));
                    dot.RenderTransform = new ScaleTransform(1, 1);
                }
            }
        }

        private static Color GetBrandHeroDotColor(bool active)
        {
            return active
                ? Color.FromArgb(230, 255, 255, 255)
                : Color.FromArgb(115, 128, 128, 128);
        }

        private void AttachBrandHeroDragHandlers(FrameworkElement root, TranslateTransform transform)
        {
            root.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((sender, args) =>
            {
                if (IsBrandHeroDotEvent(args.OriginalSource))
                {
                    return;
                }

                StopBrandHeroAutoTimer();
                _brandHeroDragActive = true;
                _brandHeroDragging = false;
                _brandHeroDragStartPoint = args.GetPosition(root);
                _brandHeroDragStartTime = DateTime.UtcNow;
                _brandHeroDragBaseX = transform.X;
                transform.BeginAnimation(TranslateTransform.XProperty, null);
                transform.X = _brandHeroDragBaseX;
                root.CaptureMouse();
            }), true);

            root.AddHandler(UIElement.PreviewMouseMoveEvent, new MouseEventHandler((sender, args) =>
            {
                if (!_brandHeroDragActive || args.LeftButton != MouseButtonState.Pressed)
                {
                    return;
                }

                var point = args.GetPosition(root);
                var deltaX = point.X - _brandHeroDragStartPoint.X;
                if (!_brandHeroDragging && Math.Abs(deltaX) < 8)
                {
                    return;
                }

                _brandHeroDragging = true;
                transform.X = RubberBandBrandHeroDragX(_brandHeroDragBaseX + deltaX);
                args.Handled = true;
            }), true);

            root.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((sender, args) =>
            {
                if (!_brandHeroDragActive)
                {
                    return;
                }

                _brandHeroDragActive = false;
                root.ReleaseMouseCapture();
                var point = args.GetPosition(root);
                var deltaX = point.X - _brandHeroDragStartPoint.X;
                var elapsedMs = Math.Max(1, (DateTime.UtcNow - _brandHeroDragStartTime).TotalMilliseconds);
                var velocityX = deltaX / elapsedMs * 1000;
                if (_brandHeroDragging && (Math.Abs(deltaX) >= 56 || Math.Abs(velocityX) >= 500))
                {
                    SwitchBrandHeroSlideByDrag(deltaX < 0 || velocityX < -500 ? 1 : -1);
                    args.Handled = true;
                    return;
                }

                AnimateBrandHeroDragBack(transform);
                RestartBrandHeroAutoTimer();
                if (_brandHeroDragging)
                {
                    args.Handled = true;
                }

                _brandHeroDragging = false;
            }), true);

            root.LostMouseCapture += (sender, args) =>
            {
                if (!_brandHeroDragActive)
                {
                    return;
                }

                _brandHeroDragActive = false;
                AnimateBrandHeroDragBack(transform);
                RestartBrandHeroAutoTimer();
            };
        }

        private bool IsBrandHeroDotEvent(object originalSource)
        {
            var current = originalSource as DependencyObject;
            while (current != null)
            {
                if (current is Button button && _brandHeroDotButtons.Contains(button))
                {
                    return true;
                }

                current = VisualTreeHelper.GetParent(current);
            }

            return false;
        }

        private void AnimateBrandHeroDragBack(TranslateTransform transform)
        {
            AnimateBrandHeroTrackToCurrent(true);
        }

        private void SwitchBrandHeroSlideByDrag(int direction)
        {
            if (_brandHeroPages.Length == 0)
            {
                _brandHeroPages = CreateBrandHeroSlidePages(CreateBrandHeroSlideGroups());
            }

            var pageCount = _brandHeroPages.Length;
            if (pageCount == 0)
            {
                return;
            }

            var next = Math.Max(0, Math.Min(pageCount - 1, _brandHeroSlideIndex + (direction >= 0 ? 1 : -1)));
            _brandHeroDragging = false;
            SetBrandHeroSlideIndex(next, true);
            RestartBrandHeroAutoTimer();
        }

        private void EnsureBrandHeroAutoTimer()
        {
            if (_brandHeroAutoTimer == null)
            {
                _brandHeroAutoTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromSeconds(4)
                };
                _brandHeroAutoTimer.Tick += (sender, args) => AutoAdvanceBrandHeroSlide();
            }

            RestartBrandHeroAutoTimer();
        }

        private void RestartBrandHeroAutoTimer()
        {
            if (_brandHeroAutoTimer == null)
            {
                return;
            }

            _brandHeroAutoTimer.Stop();
            if (IsBrandHeroAutoSwitchAllowed())
            {
                _brandHeroAutoTimer.Start();
            }
        }

        private void StopBrandHeroAutoTimer()
        {
            _brandHeroAutoTimer?.Stop();
        }

        private bool IsBrandHeroAutoSwitchAllowed()
        {
            return _brandMainModule == BrandMainModule.AppCenter
                && string.IsNullOrWhiteSpace(_brandSelectedToolKey)
                && string.IsNullOrWhiteSpace(_brandSelectedCategoryTitle)
                && _brandPanelWindow?.IsVisible == true;
        }

        private void AutoAdvanceBrandHeroSlide()
        {
            if (!IsBrandHeroAutoSwitchAllowed() || _brandHeroDragActive)
            {
                StopBrandHeroAutoTimer();
                return;
            }

            if (_brandHeroPages.Length == 0)
            {
                _brandHeroPages = CreateBrandHeroSlidePages(CreateBrandHeroSlideGroups());
            }

            var pageCount = _brandHeroPages.Length;
            if (pageCount <= 1)
            {
                StopBrandHeroAutoTimer();
                return;
            }

            if (_brandHeroSlideIndex >= pageCount - 1)
            {
                _brandHeroAutoDirection = -1;
            }
            else if (_brandHeroSlideIndex <= 0)
            {
                _brandHeroAutoDirection = 1;
            }

            _brandHeroSlideDirection = _brandHeroAutoDirection;
            SetBrandHeroSlideIndex(_brandHeroSlideIndex + _brandHeroAutoDirection, true);
        }

        private static BrandHeroSlidePage[] CreateBrandHeroSlidePages(BrandHeroSlideGroup[] groups)
        {
            if (groups.Length == 0)
            {
                return Array.Empty<BrandHeroSlidePage>();
            }

            var pages = new List<BrandHeroSlidePage>();
            var lastStartIndex = Math.Max(0, groups.Length - BrandHeroCardsPerPage);
            for (var index = 0; index <= lastStartIndex; index += BrandHeroSlideStep)
            {
                var count = Math.Min(BrandHeroCardsPerPage, groups.Length - index);
                var items = new BrandHeroSlideGroup[count];
                Array.Copy(groups, index, items, 0, count);
                pages.Add(new BrandHeroSlidePage(items));
            }

            return pages.ToArray();
        }

        private static BrandHeroSlideGroup[] CreateBrandHeroSlideGroups()
        {
            return new[]
            {
                new BrandHeroSlideGroup("Assets\\BrandHero\\hero-1.png"),
                new BrandHeroSlideGroup("Assets\\BrandHero\\hero-2.png"),
                new BrandHeroSlideGroup("Assets\\BrandHero\\hero-3.png"),
                new BrandHeroSlideGroup("Assets\\BrandHero\\hero-4.png")
            };
        }

        private UIElement CreateBrandSectionHeader(string title, string? actionText, Action? action)
        {
            var grid = new Grid { Margin = new Thickness(0, 4, 0, 10) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            });
            if (!string.IsNullOrWhiteSpace(actionText))
            {
                var button = new Button
                {
                    Content = actionText,
                    Height = 28,
                    Padding = new Thickness(10, 0, 10, 0),
                    Background = Brushes.Transparent,
                    BorderBrush = Brushes.Transparent,
                    Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                    Cursor = System.Windows.Input.Cursors.Arrow,
                    FocusVisualStyle = null
                };
                button.Template = CreateTransparentButtonTemplate();
                if (action != null)
                {
                    button.Click += (sender, args) => action();
                }
                Grid.SetColumn(button, 1);
                grid.Children.Add(button);
            }
            return grid;
        }

        private UIElement CreateBrandSubSectionTitle(string title)
        {
            return new TextBlock
            {
                Text = title,
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                Margin = new Thickness(2, 0, 0, 8)
            };
        }

        private UIElement CreateBrandSearchEmptyPanel(string query)
        {
            var border = new Border
            {
                MinHeight = 116,
                Margin = new Thickness(0, 4, 10, 0),
                Padding = new Thickness(18, 16, 18, 16),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1)
            };
            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(new TextBlock
            {
                Text = "没有找到相关插件",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            stack.Children.Add(new TextBlock
            {
                Text = "请尝试搜索其他关键词：" + query,
                FontSize = 12,
                Margin = new Thickness(0, 8, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });
            border.Child = stack;
            return border;
        }

        private UIElement CreateBrandToolGrid(IEnumerable<BrandToolCard> cards)
        {
            var grid = new UniformGrid
            {
                Columns = 2,
                Margin = new Thickness(0, 0, 0, 18)
            };
            foreach (var card in cards)
            {
                grid.Children.Add(CreateBrandToolCard(card));
            }
            return grid;
        }

        private UIElement CreateBrandToolCard(BrandToolCard card)
        {
            var border = new Border
            {
                Height = 76,
                Margin = new Thickness(0, 0, 10, 10),
                Padding = new Thickness(12),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme))
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = CreateBrandMenuIcon(card.IconKind, DockPalette.ActiveIcon);
            icon.Width = 26;
            icon.Height = 26;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = card.Title, FontSize = 13, Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)) });
            text.Children.Add(new TextBlock { Text = card.Description, FontSize = 11, Margin = new Thickness(0, 2, 0, 0), Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            var action = CreateBrandMiniActionButton(card.ActionText, null);
            Grid.SetColumn(action, 2);
            grid.Children.Add(action);
            border.Child = grid;
            return border;
        }

        private UIElement CreateBrandCategoryGrid(IEnumerable<Tuple<string, string, BrandMenuIconKind>> categories)
        {
            var grid = new UniformGrid
            {
                Columns = 2,
                Margin = new Thickness(0, 0, 0, 18)
            };
            foreach (var category in categories)
            {
                var button = new Button
                {
                    Margin = new Thickness(0, 0, 12, 10),
                    Padding = new Thickness(0),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Stretch,
                    Background = Brushes.Transparent,
                    BorderBrush = Brushes.Transparent,
                    Cursor = System.Windows.Input.Cursors.Arrow,
                    FocusVisualStyle = null
                };
                button.Template = CreateStretchTransparentButtonTemplate();
                button.Content = CreateBrandCategoryCard(category.Item1, category.Item2, category.Item3);
                button.Click += (sender, args) =>
                {
                    _brandSelectedToolKey = null;
                    _brandSelectedCategoryTitle = category.Item1;
                    RefreshBrandPanelContent();
                };
                grid.Children.Add(button);
            }
            return grid;
        }

        private UIElement CreateBrandCategoryCard(string title, string description, BrandMenuIconKind iconKind)
        {
            var border = new Border
            {
                Height = 50,
                Padding = new Thickness(14, 0, 14, 0),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme))
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            var icon = CreateBrandMenuIcon(iconKind, DockPalette.ActiveIcon);
            icon.Width = 20;
            icon.Height = 20;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock { Text = title, FontSize = 13, Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)) });
            stack.Children.Add(new TextBlock { Text = description, FontSize = 11, Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)), TextTrimming = TextTrimming.CharacterEllipsis });
            Grid.SetColumn(stack, 1);
            grid.Children.Add(stack);
            var open = CreateBrandOpenArrowIcon(DockPalette.SecondaryText(_isLightTheme));
            open.Width = 15;
            open.Height = 15;
            open.HorizontalAlignment = HorizontalAlignment.Right;
            open.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(open, 2);
            grid.Children.Add(open);
            border.Child = grid;
            return border;
        }

        private UIElement CreateBrandCategoryView(string title)
        {
            var stack = new StackPanel();
            stack.Children.Add(CreateBrandBackTitleHeader(title, () =>
            {
                _brandSelectedCategoryTitle = null;
                RefreshBrandPanelContent();
            }));
            stack.Children.Add(CreateBrandToolGrid(CreateBrandCategoryToolCards()));
            return stack;
        }

        private UIElement CreateBrandToolDetailView(LauncherTool tool)
        {
            var stack = new StackPanel
            {
                Margin = new Thickness(0, 0, 2, 0)
            };
            stack.Children.Add(CreateBrandToolDetailToolbar(tool));

            stack.Children.Add(CreateBrandToolDetailHero(tool));
            stack.Children.Add(CreateBrandToolMetricGrid());
            stack.Children.Add(CreateBrandToolDescriptionPanel());
            stack.Children.Add(CreateBrandToolFeatureGrid(new[]
            {
                "支持本地原生执行",
                "遵循 CorelDRAW 宿主生命周期",
                "可固定到 Dock 工具条",
                "支持启动台统一管理",
                "任务日志可追踪",
                "适配深浅外观主题"
            }));
            return stack;
        }

        private UIElement CreateBrandToolDetailHero(LauncherTool tool)
        {
            var border = new Border
            {
                Margin = new Thickness(4, 2, 4, 12),
                Padding = new Thickness(18, 16, 18, 16),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var iconTile = new Border
            {
                Width = 58,
                Height = 58,
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.ActiveBackground(_isLightTheme)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };
            var icon = CreateBrandMenuIcon(tool.IconKind, DockPalette.ActiveIcon);
            icon.Width = 32;
            icon.Height = 32;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            iconTile.Child = icon;
            Grid.SetColumn(iconTile, 0);
            grid.Children.Add(iconTile);

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = tool.Title,
                FontSize = 19,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            });
            titleRow.Children.Add(CreateBrandToolVersionPill("v2.2.5"));
            text.Children.Add(titleRow);
            text.Children.Add(new TextBlock
            {
                Text = "CorelDRAW 原生增强工具，适合高频生产流程。",
                FontSize = 12,
                Margin = new Thickness(0, 8, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                TextWrapping = TextWrapping.Wrap
            });
            text.Children.Add(new TextBlock
            {
                Text = "本地执行 · 生命周期托管 · 支持启动台与 Dock 快捷入口",
                FontSize = 11,
                Margin = new Thickness(0, 8, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme)),
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Top
            };
            actions.Children.Add(CreateBrandMiniActionButton("启动", () => LaunchTool(tool)));
            Grid.SetColumn(actions, 2);
            grid.Children.Add(actions);

            border.Child = grid;
            return border;
        }

        private UIElement CreateBrandToolDetailToolbar(LauncherTool tool)
        {
            var row = new Grid
            {
                MinHeight = 28,
                Margin = new Thickness(4, 0, 4, 8),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var back = CreateBrandBackIconButton(() =>
            {
                _brandSelectedToolKey = null;
                RefreshBrandPanelContent();
            });
            if (back is FrameworkElement backElement)
            {
                backElement.Margin = new Thickness(0);
                backElement.VerticalAlignment = VerticalAlignment.Center;
            }

            Grid.SetColumn(back, 0);
            row.Children.Add(back);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            actions.Children.Add(CreateBrandIconActionButton(BrandMenuIconKind.Favorite, "收藏", null));
            actions.Children.Add(CreateBrandIconActionButton(BrandMenuIconKind.Pin, "钉", null));
            Grid.SetColumn(actions, 1);
            row.Children.Add(actions);
            return row;
        }

        private UIElement CreateBrandToolVersionPill(string text)
        {
            return new Border
            {
                Height = 22,
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(8, 0, 8, 0),
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(DockPalette.ActiveBackground(_isLightTheme)),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 11,
                    Foreground = new SolidColorBrush(DockPalette.ActiveIcon),
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        private UIElement CreateBrandToolMetricGrid()
        {
            var grid = new Grid
            {
                Margin = new Thickness(4, 0, 4, 12)
            };
            for (var i = 0; i < 4; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }

            var metrics = new[]
            {
                Tuple.Create("评分", "4.8"),
                Tuple.Create("使用量", "12,600"),
                Tuple.Create("开发者", "墨鱼 AI"),
                Tuple.Create("版本", "v2.2.5")
            };
            for (var i = 0; i < metrics.Length; i++)
            {
                var card = CreateBrandToolMetricCard(metrics[i].Item1, metrics[i].Item2, i == metrics.Length - 1);
                Grid.SetColumn(card, i);
                grid.Children.Add(card);
            }
            return grid;
        }

        private UIElement CreateBrandToolMetricCard(string label, string value, bool isLast)
        {
            var border = new Border
            {
                MinHeight = 54,
                Margin = new Thickness(0, 0, isLast ? 0 : 10, 0),
                Padding = new Thickness(12, 8, 12, 8),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1)
            };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = value,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            stack.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            border.Child = stack;
            return border;
        }

        private UIElement CreateBrandToolDescriptionPanel()
        {
            var border = new Border
            {
                Margin = new Thickness(4, 0, 4, 12),
                Padding = new Thickness(16, 14, 16, 14),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1)
            };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = "工具介绍",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
            });
            stack.Children.Add(new TextBlock
            {
                Text = "面向 CorelDRAW 高频生产场景设计，减少重复操作并统一执行入口。功能运行在本地宿主内，保留任务事件和日志，便于后续回溯与调试。",
                FontSize = 12,
                LineHeight = 20,
                Margin = new Thickness(0, 9, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                TextWrapping = TextWrapping.Wrap
            });
            border.Child = stack;
            return border;
        }

        private UIElement CreateBrandToolFeatureGrid(IEnumerable<string> features)
        {
            var stack = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
            stack.Children.Add(new TextBlock
            {
                Text = "功能特性",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Margin = new Thickness(0, 0, 0, 10)
            });
            var grid = new UniformGrid { Columns = 2 };
            foreach (var feature in features)
            {
                grid.Children.Add(CreateBrandToolFeatureCard(feature));
            }
            stack.Children.Add(grid);
            return stack;
        }

        private UIElement CreateBrandToolFeatureCard(string text)
        {
            var border = new Border
            {
                Height = 44,
                Margin = new Thickness(0, 0, 10, 10),
                Padding = new Thickness(12, 0, 12, 0),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1)
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var check = CreateBrandToolCheckIcon();
            Grid.SetColumn(check, 0);
            grid.Children.Add(check);
            var label = new TextBlock
            {
                Text = text,
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);
            border.Child = grid;
            return border;
        }

        private UIElement CreateBrandToolCheckIcon()
        {
            return new Viewbox
            {
                Width = 14,
                Height = 14,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new Path
                {
                    Data = Geometry.Parse("M7 13L14 20L25 8"),
                    Stroke = new SolidColorBrush(DockPalette.ActiveIcon),
                    StrokeThickness = 3.2,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Fill = Brushes.Transparent
                }
            };
        }

        private Button CreateBrandSecondaryActionButton(string text, Action? action)
        {
            var button = new Button
            {
                Height = 30,
                MinWidth = 42,
                Margin = new Thickness(0, 0, 8, 0),
                Padding = new Thickness(10, 0, 10, 0),
                Content = text,
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                FontSize = 12,
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreateBrandActionButtonTemplate();
            if (action != null)
            {
                button.Click += (sender, args) => action();
            }
            return button;
        }

        private Button CreateBrandIconActionButton(BrandMenuIconKind iconKind, string tooltip, Action? action)
        {
            var button = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(6, 0, 0, 0),
                Padding = new Thickness(0),
                Content = CreateBrandMenuIcon(iconKind, DockPalette.SecondaryText(_isLightTheme)),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreateBrandBackIconButtonTemplate();
            if (action != null)
            {
                button.Click += (sender, args) => action();
            }

            return button;
        }

        private UIElement CreateBrandBackButton(string text, Action action)
        {
            var button = new Button
            {
                Height = 30,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Content = text,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreateTransparentButtonTemplate();
            button.Click += (sender, args) => action();
            return button;
        }

        private Button CreateBrandBackIconButton(Action action)
        {
            var button = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 0, 8),
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Left,
                Content = CreateBrandBackArrowIcon(DockPalette.Text(_isLightTheme)),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreateBrandBackIconButtonTemplate();
            button.Click += (sender, args) => action();
            return button;
        }

        private UIElement CreateBrandBackTitleHeader(string title, Action action)
        {
            var grid = new Grid
            {
                Margin = new Thickness(0, 0, 0, 12),
                MinHeight = 28
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var back = new Button
            {
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Content = CreateBrandBackArrowIcon(DockPalette.Text(_isLightTheme)),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            back.Template = CreateBrandBackIconButtonTemplate();
            back.Click += (sender, args) => action();
            Grid.SetColumn(back, 0);
            grid.Children.Add(back);

            var titleBlock = new TextBlock
            {
                Text = title,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(titleBlock, 1);
            grid.Children.Add(titleBlock);
            return grid;
        }

        private static FrameworkElement CreateBrandBackArrowIcon(Color color)
        {
            return new Viewbox
            {
                Width = 16,
                Height = 16,
                Stretch = Stretch.Uniform,
                Child = new Path
                {
                    Data = Geometry.Parse("M28 12L16 24L28 36 M17 24H40"),
                    Stroke = new SolidColorBrush(color),
                    StrokeThickness = 3.2,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Fill = Brushes.Transparent
                }
            };
        }

        private static FrameworkElement CreateBrandOpenArrowIcon(Color color)
        {
            return new Viewbox
            {
                Width = 15,
                Height = 15,
                Stretch = Stretch.Uniform,
                Child = new Path
                {
                    Data = Geometry.Parse("M18 12L30 24L18 36"),
                    Stroke = new SolidColorBrush(color),
                    StrokeThickness = 3.1,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Fill = Brushes.Transparent
                }
            };
        }

        private Button CreateBrandMiniActionButton(string text, Action? action)
        {
            var button = new Button
            {
                Height = 30,
                MinWidth = 56,
                Padding = new Thickness(12, 0, 12, 0),
                Content = text,
                Background = new SolidColorBrush(DockPalette.ActiveIcon),
                Foreground = Brushes.White,
                FontSize = 12,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreateBrandActionButtonTemplate();
            if (action != null)
            {
                button.Click += (sender, args) => action();
            }
            return button;
        }

        private UIElement CreateBrandFeatureList(IEnumerable<string> features)
        {
            var stack = new StackPanel { Margin = new Thickness(4, 12, 4, 0) };
            foreach (var feature in features)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var icon = CreateBrandMenuIcon(BrandMenuIconKind.Favorite, DockPalette.ActiveIcon);
                icon.Width = 14;
                icon.Height = 14;
                icon.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(icon, 0);
                row.Children.Add(icon);
                var text = new TextBlock
                {
                    Text = feature,
                    FontSize = 12,
                    Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(text, 1);
                row.Children.Add(text);
                stack.Children.Add(row);
            }
            return stack;
        }

        private void CreateBrandPersonalCenterContent(StackPanel host)
        {
            if (_brandPersonalPage == BrandPersonalPage.Account)
            {
                host.Children.Add(CreateBrandAccountCard());
                host.Children.Add(CreateBrandSeparator());
                host.Children.Add(CreateBrandAccountList());
                return;
            }

            if (_brandPersonalPage == BrandPersonalPage.Model)
            {
                host.Children.Add(CreateBrandAiModelCenterContent());
                return;
            }

            host.Children.Add(CreateBrandNoticePanel(GetBrandPersonalPageTitle(_brandPersonalPage), "该页面将随云端账号体系逐步接入，当前先保留本地界面结构。"));
        }

        private UIElement CreateBrandAiModelCenterContent()
        {
            _config.Normalize();

            var stack = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 6),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            stack.Children.Add(CreateBrandAiModelManagementHeader());
            stack.Children.Add(CreateBrandAiModelNoticeStrip());
            stack.Children.Add(CreateBrandAiModelManagementTable());

            return stack;
        }

        private UIElement CreateBrandAiModelManagementHeader()
        {
            var grid = new Grid
            {
                Margin = new Thickness(0, 0, 0, 12),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var copy = new StackPanel();
            copy.Children.Add(new TextBlock
            {
                Text = "模型管理",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
            });
            copy.Children.Add(new TextBlock
            {
                Text = "配置 API Key 添加更多可用模型；预置模型默认使用稳定版本。",
                FontSize = 11,
                Margin = new Thickness(0, 6, 16, 0),
                LineHeight = 16,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme))
            });
            Grid.SetColumn(copy, 0);
            grid.Children.Add(copy);

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Top
            };
            actions.Children.Add(CreateBrandAiModelCompactActionButton("+ 添加模型", () => ShowBrandAiModelEditor(null)));
            var buy = CreateBrandAiModelCompactActionButton("购买 AI 能量", () => ShowBrandSimpleDialog("购买 AI 能量", "这里将接入官方 AI 能量购买与余额流水。当前先保留入口。", "知道了"));
            buy.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(buy);
            Grid.SetColumn(actions, 1);
            grid.Children.Add(actions);

            return grid;
        }

        private Button CreateBrandAiModelCompactActionButton(string text, Action action)
        {
            var button = new Button
            {
                MinWidth = text.Length > 7 ? 96 : 80,
                Height = 28,
                Padding = new Thickness(12, 0, 12, 0),
                Content = text,
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                FontSize = 12,
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreateBrandActionButtonTemplate();
            button.Click += (sender, args) => action();
            return button;
        }

        private UIElement CreateBrandAiModelNoticeStrip()
        {
            var grid = new Grid
            {
                MinHeight = 30,
                Margin = new Thickness(0, 0, 0, 0)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(26) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var icon = CreateBrandMenuIcon(BrandMenuIconKind.Info, DockPalette.SecondaryText(_isLightTheme));
            icon.Width = 15;
            icon.Height = 15;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var text = new TextBlock
            {
                Text = "添加的自定义模型仅在本地环境中使用；官方模型需消耗 AI 能量。",
                FontSize = 11,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);

            return new Border
            {
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(DockPalette.ThemeTrackBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Child = grid
            };
        }

        private UIElement CreateBrandAiModelManagementTable()
        {
            var rows = new StackPanel();
            rows.Children.Add(CreateBrandAiModelTableHeader());

            var rowCount = 0;
            foreach (var model in _config.AiModels.CustomModels)
            {
                rows.Children.Add(CreateBrandAiModelRowSeparator());
                rows.Children.Add(CreateBrandAiModelCustomTableRow(model));
                rowCount++;
            }

            foreach (var model in _config.AiModels.OfficialModels.OrderBy(item => item.SortOrder))
            {
                rows.Children.Add(CreateBrandAiModelRowSeparator());
                rows.Children.Add(CreateBrandAiModelOfficialTableRow(model));
                rowCount++;
            }

            if (rowCount == 0)
            {
                rows.Children.Add(CreateBrandAiModelRowSeparator());
                rows.Children.Add(CreateBrandAiModelTableEmptyRow());
            }

            return new Border
            {
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Child = rows
            };
        }

        private UIElement CreateBrandAiModelTableHeader()
        {
            var grid = CreateBrandAiModelTableGrid(34);
            grid.Background = new SolidColorBrush(DockPalette.ThemeTrackBackground(_isLightTheme));
            grid.Children.Add(CreateBrandAiModelTableHeaderCell("模型", 0, TextAlignment.Left));
            grid.Children.Add(CreateBrandAiModelTableHeaderCell("服务商", 1, TextAlignment.Left));
            grid.Children.Add(CreateBrandAiModelTableHeaderCell("操作", 2, TextAlignment.Center));
            return grid;
        }

        private UIElement CreateBrandAiModelTableHeaderCell(string text, int column, TextAlignment alignment)
        {
            var cell = new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = alignment,
                Margin = column == 0 ? new Thickness(14, 0, 10, 0) : new Thickness(10, 0, 10, 0)
            };
            Grid.SetColumn(cell, column);
            return cell;
        }

        private Grid CreateBrandAiModelTableGrid(double minHeight)
        {
            var grid = new Grid
            {
                MinHeight = minHeight,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
            return grid;
        }

        private UIElement CreateBrandAiModelCustomTableRow(CustomAiModelConfig model)
        {
            var operations = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };

            operations.Children.Add(CreateBrandAiModelInlineIconButton(BrandMenuIconKind.Edit, "编辑", () => ShowBrandAiModelEditor(model)));
            operations.Children.Add(CreateBrandAiModelInlineIconButton(BrandMenuIconKind.Remove, "删除", () => DeleteBrandAiModel(model), danger: true));
            operations.Children.Add(CreateBrandAiModelSwitch(model.Enabled, () =>
            {
                model.Enabled = !model.Enabled;
                model.UpdatedAtUtc = DateTime.UtcNow;
                SaveConfig();
                RefreshBrandPanelContent();
            }));

            return CreateBrandAiModelTableRow(
                model.Provider,
                model.DisplayName,
                model.Provider,
                operations);
        }

        private UIElement CreateBrandAiModelOfficialTableRow(OfficialAiModelConfig model)
        {
            var operations = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };

            operations.Children.Add(CreateBrandAiModelSwitch(model.Enabled, () =>
            {
                model.Enabled = !model.Enabled;
                SaveConfig();
                RefreshBrandPanelContent();
            }));

            return CreateBrandAiModelTableRow(
                model.Provider,
                model.DisplayName,
                model.Provider,
                operations);
        }

        private UIElement CreateBrandAiModelTableRow(
            string provider,
            string name,
            string service,
            UIElement operations)
        {
            var grid = CreateBrandAiModelTableGrid(44);
            grid.Background = Brushes.Transparent;

            var modelCell = new Grid
            {
                Margin = new Thickness(14, 6, 10, 6),
                VerticalAlignment = VerticalAlignment.Center
            };
            modelCell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            modelCell.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var logo = CreateBrandAiModelLogo(provider);
            logo.SetValue(FrameworkElement.WidthProperty, 28.0);
            logo.SetValue(FrameworkElement.HeightProperty, 28.0);
            Grid.SetColumn(logo, 0);
            modelCell.Children.Add(logo);

            var info = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            var nameText = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(name) ? "未命名模型" : name,
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };

            info.Children.Add(nameText);
            Grid.SetColumn(info, 1);
            modelCell.Children.Add(info);

            Grid.SetColumn(modelCell, 0);
            grid.Children.Add(modelCell);

            var providerText = new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(service) ? "未配置" : service,
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 10, 0)
            };
            Grid.SetColumn(providerText, 1);
            grid.Children.Add(providerText);

            Grid.SetColumn(operations, 2);
            grid.Children.Add(operations);

            var row = new Border
            {
                MinHeight = 44,
                Background = Brushes.Transparent,
                Child = grid
            };
            row.MouseEnter += (sender, args) => row.Background = new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme));
            row.MouseLeave += (sender, args) => row.Background = Brushes.Transparent;
            return row;
        }

        private UIElement CreateBrandAiModelSourceBadge(string text)
        {
            return new Border
            {
                Margin = new Thickness(6, 0, 0, 0),
                Padding = new Thickness(5, 1, 5, 1),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(DockPalette.ThemeTrackBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 10,
                    Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        private UIElement CreateBrandAiModelTableEmptyRow()
        {
            return new Border
            {
                MinHeight = 56,
                Background = Brushes.Transparent,
                Child = new TextBlock
                {
                    Text = "暂无可用模型。请添加自定义模型，或稍后启用官方模型。",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(14, 0, 14, 0)
                }
            };
        }

        private UIElement CreateBrandAiModelCustomCard()
        {
            var card = CreateBrandAiModelCardShell();
            card.Margin = new Thickness(0, 0, 0, 16);

            var stack = new StackPanel();
            stack.Children.Add(CreateBrandAiModelCardHeader(
                "自定义 AI 模型",
                "使用自己的 API Key 接入，默认模型会用于文字识别与文字翻译。",
                CreateBrandAiModelHeaderActionButton("+ 添加模型", true, () => ShowBrandAiModelEditor(null))));

            if (_config.AiModels.CustomModels.Count == 0)
            {
                stack.Children.Add(CreateBrandAiModelEmptyState());
            }
            else
            {
                var index = 0;
                foreach (var model in _config.AiModels.CustomModels)
                {
                    var row = CreateBrandAiModelCustomRow(model, index == 0);
                    stack.Children.Add(row);
                    index++;
                }
            }

            card.Child = stack;
            return card;
        }

        private UIElement CreateBrandAiModelOfficialCard()
        {
            var card = CreateBrandAiModelCardShell();
            var stack = new StackPanel();
            stack.Children.Add(CreateBrandAiModelCardHeader(
                "官方 AI 模型",
                "使用 Moyu.Cdr 能量调用，无需单独维护 API Key。",
                CreateBrandAiModelHeaderActionButton("购买 AI 能量", false, () => ShowBrandSimpleDialog("购买 AI 能量", "这里将接入官方 AI 能量购买与余额流水。当前先保留入口。", "知道了"))));

            foreach (var model in _config.AiModels.OfficialModels.OrderBy(item => item.SortOrder))
            {
                if (stack.Children.Count > 1)
                {
                    stack.Children.Add(CreateBrandAiModelRowSeparator());
                }

                stack.Children.Add(CreateBrandAiModelOfficialRow(model));
            }

            card.Child = stack;
            return card;
        }

        private Border CreateBrandAiModelCardShell()
        {
            return new Border
            {
                Padding = new Thickness(16, 12, 16, 10),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
        }

        private UIElement CreateBrandAiModelCardHeader(string title, string description, UIElement? action)
        {
            var grid = new Grid
            {
                MinHeight = 34,
                Margin = new Thickness(0, 0, 0, 10)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var text = new StackPanel();
            text.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 14,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
            });
            text.Children.Add(new TextBlock
            {
                Text = description,
                FontSize = 11,
                Margin = new Thickness(0, 4, 10, 0),
                LineHeight = 16,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme))
            });
            Grid.SetColumn(text, 0);
            grid.Children.Add(text);

            if (action != null)
            {
                action.SetValue(FrameworkElement.MarginProperty, new Thickness(14, 0, 0, 0));
                action.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                Grid.SetColumn(action, 1);
                grid.Children.Add(action);
            }

            return grid;
        }

        private Button CreateBrandAiModelHeaderActionButton(string text, bool primary, Action action)
        {
            var button = new Button
            {
                Width = primary ? 86 : 98,
                Height = 30,
                Padding = new Thickness(12, 0, 12, 0),
                Content = text,
                Background = new SolidColorBrush(primary ? DockPalette.ActiveIcon : DockPalette.BrandContentCard(_isLightTheme)),
                Foreground = new SolidColorBrush(primary ? Colors.White : DockPalette.SecondaryText(_isLightTheme)),
                FontSize = 12,
                BorderBrush = new SolidColorBrush(primary ? DockPalette.ActiveIcon : DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(primary ? 0 : 1),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreateBrandActionButtonTemplate();
            button.Click += (sender, args) => action();
            return button;
        }

        private UIElement CreateBrandAiModelRowSeparator()
        {
            return new Border
            {
                Height = 1,
                Margin = new Thickness(0, 0, 0, 0),
                Background = new SolidColorBrush(DockPalette.Separator(_isLightTheme))
            };
        }

        private UIElement CreateBrandAiModelEmptyState()
        {
            var border = new Border
            {
                MinHeight = 70,
                Padding = new Thickness(0, 10, 0, 8),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            border.Child = new TextBlock
            {
                Text = "还没有自定义模型。添加后可设为全局默认，用于识别和翻译链路。",
                FontSize = 12,
                LineHeight = 18,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            };
            return border;
        }

        private Border CreateBrandAiModelCustomRow(CustomAiModelConfig model, bool firstRow)
        {
            var operations = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Hidden
            };

            var toggle = CreateBrandAiModelSwitch(model.Enabled, () =>
            {
                model.Enabled = !model.Enabled;
                model.UpdatedAtUtc = DateTime.UtcNow;
                SaveConfig();
                RefreshBrandPanelContent();
            });
            operations.Children.Add(toggle);
            operations.Children.Add(CreateBrandAiModelInlineIconButton(BrandMenuIconKind.Edit, "编辑", () => ShowBrandAiModelEditor(model)));
            operations.Children.Add(CreateBrandAiModelInlineIconButton(BrandMenuIconKind.Copy, "复制", () => Clipboard.SetText(model.ModelId ?? string.Empty)));
            operations.Children.Add(CreateBrandAiModelInlineIconButton(BrandMenuIconKind.Info, "测试", () => ValidateBrandAiModel(model)));
            operations.Children.Add(CreateBrandAiModelInlineIconButton(BrandMenuIconKind.Remove, "删除", () => DeleteBrandAiModel(model), danger: true));

            var grid = new Grid
            {
                MinHeight = 64,
                Background = Brushes.Transparent
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });

            var handle = CreateBrandAiModelDragHandle();
            Grid.SetColumn(handle, 0);
            grid.Children.Add(handle);

            var logo = CreateBrandAiModelLogo(model.Provider);
            Grid.SetColumn(logo, 1);
            grid.Children.Add(logo);

            var info = new StackPanel
            {
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = model.DisplayName,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (string.Equals(model.Id, _config.AiModels.DefaultCustomModelId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(_config.AiModels.DefaultModelSource, AiModelsConfig.CustomSource, StringComparison.OrdinalIgnoreCase))
            {
                titleRow.Children.Add(CreateBrandAiModelBadge("默认"));
            }

            info.Children.Add(titleRow);
            info.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(model.ModelId) ? "未配置模型 ID" : model.ModelId,
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(info, 2);
            grid.Children.Add(info);

            Grid.SetColumn(operations, 3);
            grid.Children.Add(operations);

            var border = new Border
            {
                MinHeight = 64,
                Margin = new Thickness(0, firstRow ? 2 : 8, 0, 0),
                Padding = new Thickness(12, 10, 12, 10),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Child = grid
            };

            border.MouseEnter += (sender, args) =>
            {
                border.Background = new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme));
                operations.Visibility = Visibility.Visible;
            };

            border.MouseLeave += (sender, args) =>
            {
                border.Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme));
                operations.Visibility = Visibility.Hidden;
            };

            return border;
        }

        private UIElement CreateBrandAiModelDragHandle()
        {
            var grid = new Grid
            {
                Width = 14,
                Height = 28,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.55
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(6) });

            for (var row = 0; row < 3; row++)
            {
                for (var column = 0; column < 2; column++)
                {
                    var dot = new Ellipse
                    {
                        Width = 3.5,
                        Height = 3.5,
                        Fill = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme)),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetRow(dot, row);
                    Grid.SetColumn(dot, column);
                    grid.Children.Add(dot);
                }
            }

            return grid;
        }

        private Button CreateBrandAiModelInlineIconButton(BrandMenuIconKind iconKind, string tooltip, Action action, bool danger = false)
        {
            var button = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(5, 0, 0, 0),
                Padding = new Thickness(0),
                Content = CreateBrandMenuIcon(iconKind, danger ? DockPalette.SecondaryText(_isLightTheme) : DockPalette.SecondaryText(_isLightTheme)),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.Arrow,
                ToolTip = tooltip
            };
            button.Template = CreateBrandAiModelInlineIconButtonTemplate(DockPalette.BrandSidebarHover(_isLightTheme));
            button.Click += (sender, args) => action();
            return button;
        }

        private UIElement CreateBrandAiModelOfficialRow(OfficialAiModelConfig model)
        {
            var grid = new Grid
            {
                MinHeight = 50
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var logo = CreateBrandAiModelLogo(model.Provider);
            Grid.SetColumn(logo, 0);
            grid.Children.Add(logo);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock
            {
                Text = model.DisplayName,
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            info.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(model.ModelId) ? model.Provider : model.ModelId,
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(info, 1);
            grid.Children.Add(info);

            var cost = new TextBlock
            {
                Text = model.EnergyCost + " 能量",
                FontSize = 11,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 48,
                TextAlignment = TextAlignment.Right
            };
            Grid.SetColumn(cost, 2);
            grid.Children.Add(cost);
            return new Border
            {
                MinHeight = 50,
                Padding = new Thickness(0, 4, 0, 4),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Child = grid
            };
        }

        private UIElement CreateBrandAiModelLogo(string provider)
        {
            var initial = string.IsNullOrWhiteSpace(provider) ? "AI" : provider.Trim().Substring(0, Math.Min(2, provider.Trim().Length));
            var mark = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = initial,
                    FontSize = 10,
                    FontWeight = FontWeights.Normal,
                    Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };

            var border = new Border
            {
                Width = 28,
                Height = 28,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(DockPalette.ThemeTrackBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Child = mark
            };
            return border;
        }

        private UIElement CreateBrandAiModelBadge(string text)
        {
            return new Border
            {
                Margin = new Thickness(8, 0, 0, 0),
                Padding = new Thickness(6, 1, 6, 1),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(DockPalette.ActiveBackground(_isLightTheme)),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 10,
                    Foreground = new SolidColorBrush(DockPalette.ActiveIcon),
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        private Button CreateBrandAiModelSwitch(bool active, Action action)
        {
            var knob = new Border
            {
                Width = 14,
                Height = 14,
                CornerRadius = new CornerRadius(7),
                Background = new SolidColorBrush(active ? Colors.White : DockPalette.TertiaryText(_isLightTheme)),
                HorizontalAlignment = active ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 4, 0)
            };
            var trackContent = new Grid
            {
                Width = 36,
                Height = 22,
                ClipToBounds = true,
                Children =
                {
                    knob
                }
            };
            var track = new Border
            {
                Width = 36,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = new SolidColorBrush(active ? DockPalette.ActiveIcon : DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                ClipToBounds = true,
                Child = trackContent
            };

            var button = new Button
            {
                Width = 44,
                Height = 28,
                Padding = new Thickness(0),
                Margin = new Thickness(0),
                Content = track,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.Arrow,
                ToolTip = active ? "停用" : "启用"
            };
            button.Template = CreateCenteredTransparentButtonTemplate();
            button.Click += (sender, args) => action();
            return button;
        }

        private Button CreateBrandAiModelMoreButton(ContextMenu menu)
        {
            var button = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(0),
                Content = new TextBlock
                {
                    Text = "⋯",
                    FontSize = 18,
                    Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                },
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.Arrow,
                ContextMenu = menu
            };
            button.Template = CreateBrandBackIconButtonTemplate();
            button.Click += (sender, args) =>
            {
                button.ContextMenu.IsOpen = true;
            };
            return button;
        }

        private ContextMenu CreateBrandAiModelContextMenu(CustomAiModelConfig model)
        {
            var menu = new ContextMenu
            {
                Padding = new Thickness(6),
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Placement = PlacementMode.Bottom,
                StaysOpen = false
            };
            menu.Template = CreateLauncherContextMenuTemplate(_isLightTheme);
            menu.ItemContainerStyle = CreateLauncherMenuItemStyle();
            menu.Items.Add(CreateLauncherMenuItem("编辑", BrandMenuIconKind.Edit, () => ShowBrandAiModelEditor(model)));
            menu.Items.Add(CreateLauncherMenuItem("设为默认", BrandMenuIconKind.Favorite, () => SetBrandAiModelDefault(model)));
            menu.Items.Add(CreateLauncherMenuItem("测试可用性", BrandMenuIconKind.Info, () => ValidateBrandAiModel(model)));
            menu.Items.Add(CreateLauncherMenuItem("复制模型ID", BrandMenuIconKind.Asset, () => Clipboard.SetText(model.ModelId ?? string.Empty)));
            menu.Items.Add(CreateLauncherMenuItem("删除", BrandMenuIconKind.Remove, () => DeleteBrandAiModel(model), danger: true));
            return menu;
        }

        private void SetBrandAiModelDefault(CustomAiModelConfig model)
        {
            _config.AiModels.DefaultModelSource = AiModelsConfig.CustomSource;
            _config.AiModels.DefaultCustomModelId = model.Id;
            model.Enabled = true;
            model.UpdatedAtUtc = DateTime.UtcNow;
            SaveConfig();
            RefreshBrandPanelContent();
        }

        private async void ValidateBrandAiModel(CustomAiModelConfig model)
        {
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(model.Endpoint))
            {
                missing.Add("API 地址");
            }

            if (string.IsNullOrWhiteSpace(model.ModelId))
            {
                missing.Add("模型 ID");
            }

            if (string.IsNullOrWhiteSpace(model.GetApiKey()))
            {
                missing.Add("API Key");
            }

            if (missing.Count > 0)
            {
                ShowBrandSimpleDialog("测试可用性", "请先补全：" + string.Join("、", missing), "知道了");
                return;
            }

            var result = await TestBrandAiModelConnectionAsync(model.Provider, model.Endpoint, model.ModelId, model.GetApiKey(), model.HttpProxy).ConfigureAwait(true);
            ShowBrandSimpleDialog(
                result.Success ? "连接成功" : "连接失败",
                result.Success ? "模型连接测试通过，可以正常保存和使用。" : result.Message,
                "知道了");
        }

        private void DeleteBrandAiModel(CustomAiModelConfig model)
        {
            _config.AiModels.CustomModels.RemoveAll(item => string.Equals(item.Id, model.Id, StringComparison.OrdinalIgnoreCase));
            if (string.Equals(_config.AiModels.DefaultCustomModelId, model.Id, StringComparison.OrdinalIgnoreCase))
            {
                _config.AiModels.DefaultCustomModelId = string.Empty;
            }

            SaveConfig();
            RefreshBrandPanelContent();
        }

        private void ShowBrandAiModelEditor(CustomAiModelConfig? existing)
        {
            _brandAiModelDrawerEditingId = existing?.Id;
            _brandAiModelDrawerExpandedProvider = existing?.Provider;
            _brandAiModelDialogEntryProvider = null;
            _brandAiModelDrawerAdvancedOpen = false;
            _brandAiModelDialogCustomMode = existing != null && IsBrandAiCustomModel(existing);
            _brandAiModelDialogPage = existing == null ? BrandAiModelDialogPage.Home : BrandAiModelDialogPage.Detail;

            var dialog = EnsureBrandAiModelDialogWindow();
            RefreshBrandAiModelDialogContent();
            dialog.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!dialog.IsVisible)
                {
                    if (_brandPanelWindow != null && dialog.Owner == null)
                    {
                        dialog.Owner = _brandPanelWindow;
                    }

                    dialog.ShowDialog();
                }
                else
                {
                    dialog.Activate();
                }
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void ShowBrandAiModelProviderDetail(string provider)
        {
            var selected = ResolveBrandAiProviderTemplate(CreateBrandAiProviderTemplates(), provider);
            _brandAiModelDrawerEditingId = null;
            _brandAiModelDrawerExpandedProvider = selected.Provider;
            _brandAiModelDialogEntryProvider = selected;
            _brandAiModelDrawerAdvancedOpen = false;
            _brandAiModelDialogCustomMode = false;
            _brandAiModelDialogPage = BrandAiModelDialogPage.Detail;

            var dialog = EnsureBrandAiModelDialogWindow();
            RefreshBrandAiModelDialogContent();
            if (!dialog.IsVisible)
            {
                if (_brandPanelWindow != null)
                {
                    dialog.Owner = _brandPanelWindow;
                }

                dialog.ShowDialog();
            }
            else
            {
                dialog.Activate();
            }
        }

        private void ShowBrandAiModelCustomDetail()
        {
            _brandAiModelDrawerEditingId = null;
            _brandAiModelDrawerExpandedProvider = null;
            _brandAiModelDialogEntryProvider = null;
            _brandAiModelDrawerAdvancedOpen = false;
            _brandAiModelDialogCustomMode = true;
            _brandAiModelDialogPage = BrandAiModelDialogPage.Detail;

            var dialog = EnsureBrandAiModelDialogWindow();
            RefreshBrandAiModelDialogContent();
            if (!dialog.IsVisible)
            {
                if (_brandPanelWindow != null)
                {
                    dialog.Owner = _brandPanelWindow;
                }

                dialog.ShowDialog();
            }
            else
            {
                dialog.Activate();
            }
        }

        private Window EnsureBrandAiModelDialogWindow()
        {
            if (_brandAiModelDialogWindow != null)
            {
                return _brandAiModelDialogWindow;
            }

            var dialog = new Window
            {
                Width = BrandAiModelDialogWidth,
                MinWidth = BrandAiModelDialogWidth,
                MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height - 48),
                SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                SnapsToDevicePixels = true,
                UseLayoutRounding = true
            };
            dialog.SourceInitialized += (sender, args) =>
            {
                ApplyDwmRoundedCorners(dialog);
            };
            dialog.Closed += (sender, args) =>
            {
                if (_brandAiModelDialogWindow == dialog)
                {
                    _brandAiModelDialogWindow = null;
                }
            };
            dialog.Content = CreateBrandAiModelEditorDrawer();
            _brandAiModelDialogWindow = dialog;
            return dialog;
        }

        private void RefreshBrandAiModelDialogContent()
        {
            var dialog = _brandAiModelDialogWindow;
            if (dialog == null)
            {
                return;
            }

            dialog.Width = BrandAiModelDialogWidth;
            dialog.MinWidth = BrandAiModelDialogWidth;
            dialog.MaxHeight = Math.Max(480, SystemParameters.WorkArea.Height - 48);
            dialog.SizeToContent = SizeToContent.Height;
            dialog.Content = CreateBrandAiModelEditorDrawer();
            dialog.InvalidateMeasure();
        }

        private void CloseBrandAiModelDrawer()
        {
            _brandAiModelDrawerEditingId = null;
            _brandAiModelDrawerExpandedProvider = null;
            _brandAiModelDialogEntryProvider = null;
            _brandAiModelDrawerAdvancedOpen = false;
            _brandAiModelDialogCustomMode = false;
            _brandAiModelDialogPage = BrandAiModelDialogPage.Home;
            if (_brandAiModelDialogWindow != null)
            {
                _brandAiModelDialogWindow.Close();
                _brandAiModelDialogWindow = null;
            }
        }

        private CustomAiModelConfig? GetBrandAiModelDrawerEditingModel()
        {
            if (string.IsNullOrWhiteSpace(_brandAiModelDrawerEditingId))
            {
                return null;
            }

            return _config.AiModels.CustomModels.FirstOrDefault(item => string.Equals(item.Id, _brandAiModelDrawerEditingId, StringComparison.OrdinalIgnoreCase));
        }

        private UIElement CreateBrandAiModelEditorDrawer()
        {
            if (_brandAiModelDialogPage == BrandAiModelDialogPage.Home)
            {
                return CreateBrandAiModelAddDrawer();
            }

            return CreateBrandAiModelEditDrawer(GetBrandAiModelDrawerEditingModel(), _brandAiModelDialogEntryProvider);
        }

        private UIElement CreateBrandAiModelAddDrawer()
        {
            var providerItems = CreateBrandAiProviderTemplates();
            var content = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            content.Children.Add(CreateBrandAiCustomModelTile(providerItems));
            content.Children.Add(CreateBrandAiProviderGrid(providerItems));

            return CreateBrandAiDrawerShell("添加模型", content, null);
        }

        private UIElement CreateBrandAiCustomModelTile(IReadOnlyList<BrandAiProviderTemplate> providerItems)
        {
            var button = CreateBrandAiEntryTile(
                "自定义模型",
                CreateBrandAiTileLogo("LayoutFour", DockPalette.ActiveIcon),
                () => ShowBrandAiModelCustomDetail(),
                40,
                new Thickness(0, 0, 0, 8));
            return button;
        }

        private UIElement CreateBrandAiProviderGrid(IReadOnlyList<BrandAiProviderTemplate> providerItems)
        {
            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            for (var index = 0; index < providerItems.Count; index += 2)
            {
                var row = new Grid
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Margin = new Thickness(0, 0, 0, index + 2 < providerItems.Count ? 8 : 0)
                };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                var left = CreateBrandAiProviderTile(providerItems[index]);
                Grid.SetColumn(left, 0);
                row.Children.Add(left);

                if (index + 1 < providerItems.Count)
                {
                    var right = CreateBrandAiProviderTile(providerItems[index + 1]);
                    Grid.SetColumn(right, 2);
                    row.Children.Add(right);
                }

                stack.Children.Add(row);
            }

            return stack;
        }

        private UIElement CreateBrandAiProviderTile(BrandAiProviderTemplate provider)
        {
            return CreateBrandAiEntryTile(
                GetBrandAiProviderShortName(provider.Provider),
                CreateBrandAiProviderLogo(provider),
                () => ShowBrandAiModelProviderDetail(provider.Provider),
                40,
                new Thickness(0));
        }

        private Action CreateBrandAiModelAddSubmitAction(
            BrandAiProviderTemplate selected,
            TextBox? modelIdBox,
            TextBox? endpointBox,
            TextBox? nameBox,
            TextBox? proxyBox,
            TextBox? apiKeyTextBox,
            PasswordBox? apiKeyPassword)
        {
            return () =>
            {
                if (modelIdBox == null || endpointBox == null || nameBox == null || proxyBox == null || apiKeyTextBox == null || apiKeyPassword == null)
                {
                    return;
                }

                var apiKey = apiKeyPassword.Visibility == Visibility.Visible ? apiKeyPassword.Password : apiKeyTextBox.Text;
                var missing = GetBrandAiModelMissingFields(endpointBox.Text, modelIdBox.Text, apiKey);
                if (missing.Count > 0)
                {
                    ShowBrandSimpleDialog("保存 AI 模型", "请先补全：" + string.Join("、", missing), "知道了");
                    return;
                }

                SaveBrandAiModel(null, new CustomAiModelConfig
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Provider = selected.Provider,
                    DisplayName = nameBox.Text,
                    ModelId = modelIdBox.Text,
                    Endpoint = endpointBox.Text,
                    ApiFormat = "OpenAI",
                    HttpProxy = proxyBox.Text,
                    Enabled = true,
                    CreatedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                }, apiKey, true);
            };
        }

        private UIElement CreateBrandAiModelEditDrawer(CustomAiModelConfig? existing, BrandAiProviderTemplate? entryProvider)
        {
            var providerItems = CreateBrandAiProviderTemplates();
            var customMode = _brandAiModelDialogCustomMode || (existing != null && IsBrandAiCustomModel(existing));
            var model = existing == null
                ? new CustomAiModelConfig()
                : new CustomAiModelConfig
                {
                    Id = existing.Id,
                    Provider = existing.Provider,
                    DisplayName = existing.DisplayName,
                    ModelId = existing.ModelId,
                    Endpoint = existing.Endpoint,
                    ApiFormat = "OpenAI",
                    HttpProxy = existing.HttpProxy,
                    Capabilities = new List<string>(existing.Capabilities),
                    ModelMappings = existing.ModelMappings.Select(item => new AiModelMappingConfig(item.DisplayName, item.RequestModel, item.ContextWindow)).ToList(),
                    Enabled = existing.Enabled,
                    CreatedAtUtc = existing.CreatedAtUtc,
                    UpdatedAtUtc = existing.UpdatedAtUtc
                };
            if (existing != null)
            {
                model.SetApiKey(existing.GetApiKey());
            }

            var selectedProvider = customMode
                ? "自定义模型"
                : string.IsNullOrWhiteSpace(model.Provider)
                ? entryProvider?.Provider ?? providerItems.FirstOrDefault()?.Provider ?? "OpenAI"
                : model.Provider;
            var selectedProviderItem = !customMode && existing == null && entryProvider != null
                ? entryProvider
                : ResolveBrandAiProviderTemplate(providerItems, selectedProvider);
            if (!customMode)
            {
                selectedProvider = selectedProviderItem.Provider;
            }

            model.Provider = customMode ? "自定义模型" : selectedProvider;

            var providerCombo = CreateBrandAiModelComboBox(new[] { "自定义模型" }.Concat(providerItems.Select(item => item.Provider)).ToArray(), selectedProvider);
            var modelIdBox = CreateBrandAiModelTextBox(model.ModelId, "输入模型 ID");
            var endpointBox = CreateBrandAiModelTextBox(customMode ? model.Endpoint : selectedProviderItem.Endpoint, "https://api.example.com/v1");
            var fullUrlSwitch = CreateBrandAiFullUrlSwitch(IsBrandAiFullUrlEndpoint(endpointBox.Text));
            var nameBox = CreateBrandAiModelTextBox(customMode ? model.DisplayName : string.Empty, "默认使用模型 ID");
            var proxyBox = CreateBrandAiModelTextBox(model.HttpProxy, "可选，留空时使用系统网络");
            var apiKeyTextBox = CreateBrandAiModelTextBox(model.GetApiKey(), "输入 API 密钥");
            var apiKeyPassword = CreateBrandAiPasswordBox(model.GetApiKey(), "输入 API 密钥");
            var capabilityChecks = CreateBrandAiCapabilityChecks(model.Capabilities);
            var remoteModels = new List<string>();
            var mappings = model.ModelMappings.Count == 0
                ? CreateBrandAiDefaultMappings(selectedProviderItem, model.ModelId)
                : model.ModelMappings.Select(item => new AiModelMappingConfig(item.DisplayName, item.RequestModel, item.ContextWindow)).ToList();
            var mappingHost = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
            var applyingProviderTemplate = false;

            void RefreshMappings() => RefreshBrandAiMappingRows(mappingHost, mappings, modelIdBox, remoteModels);
            void RefreshCapabilities() => RefreshBrandAiCapabilitySummary(capabilityChecks);

            void ApplyServiceProvider(BrandAiProviderTemplate selected, bool keepModel)
            {
                applyingProviderTemplate = true;
                try
                {
                    selectedProvider = selected.Provider;
                    selectedProviderItem = selected;
                    model.Provider = selected.Provider;
                    providerCombo.SelectedItem = selected.Provider;
                    modelIdBox.Text = keepModel && !string.IsNullOrWhiteSpace(modelIdBox.Text) ? modelIdBox.Text : selected.ModelId;
                    endpointBox.Text = selected.Endpoint;
                    fullUrlSwitch.IsChecked = IsBrandAiFullUrlEndpoint(selected.Endpoint);
                    nameBox.Text = string.Empty;
                    remoteModels.Clear();
                    mappings.Clear();
                    mappings.AddRange(CreateBrandAiDefaultMappings(selected, modelIdBox.Text));
                    ResetBrandAiCapabilityChecks(capabilityChecks, new[] { AiModelCapabilities.TextTranslate });
                    RefreshCapabilities();
                    RefreshMappings();
                }
                finally
                {
                    applyingProviderTemplate = false;
                }
            }

            providerCombo.SelectionChanged += (sender, args) =>
            {
                if (applyingProviderTemplate)
                {
                    return;
                }

                var provider = GetBrandAiComboValue(providerCombo);
                if (string.Equals(provider, "自定义模型", StringComparison.OrdinalIgnoreCase))
                {
                    selectedProvider = "自定义模型";
                    model.Provider = "自定义模型";
                    endpointBox.Text = string.Empty;
                    fullUrlSwitch.IsChecked = false;
                    modelIdBox.Text = string.Empty;
                    nameBox.Text = string.Empty;
                    remoteModels.Clear();
                    mappings.Clear();
                    ResetBrandAiCapabilityChecks(capabilityChecks, new[] { AiModelCapabilities.TextTranslate });
                    RefreshCapabilities();
                    RefreshMappings();
                    return;
                }

                ApplyServiceProvider(ResolveBrandAiProviderTemplate(providerItems, provider), false);
            };

            if (existing == null)
            {
                if (!customMode)
                {
                    ApplyServiceProvider(selectedProviderItem, false);
                }
            }
            else
            {
                if (!customMode)
                {
                    ApplyServiceProvider(selectedProviderItem, true);
                }
            }
            if (existing != null)
            {
                endpointBox.Text = existing.Endpoint;
                fullUrlSwitch.IsChecked = IsBrandAiFullUrlEndpoint(existing.Endpoint);
                nameBox.Text = existing.DisplayName;
            }

            var body = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            body.Children.Add(CreateBrandAiLabeledField("服务商", providerCombo, true, null, string.Empty));
            body.Children.Add(CreateBrandAiEndpointField(endpointBox, fullUrlSwitch, () => ProbeBrandAiEndpointAsync(endpointBox.Text, proxyBox.Text)));
            body.Children.Add(CreateBrandAiModelIdField(modelIdBox, () => FetchBrandAiModelsAsync(endpointBox.Text, apiKeyPassword.Visibility == Visibility.Visible ? apiKeyPassword.Password : apiKeyTextBox.Text, proxyBox.Text, remoteModels, mappings, modelIdBox, RefreshMappings), remoteModels, mappings));
            body.Children.Add(CreateBrandAiLabeledField("模型展示名称", nameBox, false, null, string.Empty));
            body.Children.Add(CreateBrandAiModelApiKeyField(CreateBrandAiApiKeyLabel(() => OpenBrandAiApiKeyPage(selectedProvider, endpointBox.Text)), apiKeyTextBox, apiKeyPassword, string.Empty));
            body.Children.Add(CreateBrandAiCapabilitySelector(capabilityChecks));
            body.Children.Add(CreateBrandAiAdvancedSection(proxyBox, mappings, mappingHost, modelIdBox, RefreshMappings, () => FetchBrandAiModelsAsync(endpointBox.Text, apiKeyPassword.Visibility == Visibility.Visible ? apiKeyPassword.Password : apiKeyTextBox.Text, proxyBox.Text, remoteModels, mappings, modelIdBox, RefreshMappings), remoteModels));
            RefreshCapabilities();
            RefreshMappings();

            var submitText = "确认";
            var footer = CreateBrandAiEditDrawerFooter(
                CloseBrandAiModelDrawer,
                () =>
                {
                    if (existing == null)
                    {
                        if (customMode)
                        {
                            providerCombo.SelectedItem = "自定义模型";
                            endpointBox.Text = string.Empty;
                            modelIdBox.Text = string.Empty;
                            nameBox.Text = string.Empty;
                            remoteModels.Clear();
                            mappings.Clear();
                        }
                        else
                        {
                            ApplyServiceProvider(selectedProviderItem, false);
                        }

                        proxyBox.Text = string.Empty;
                        apiKeyPassword.Password = string.Empty;
                        apiKeyTextBox.Text = string.Empty;
                        ResetBrandAiCapabilityChecks(capabilityChecks, new[] { AiModelCapabilities.TextTranslate });
                    }
                    else
                    {
                        if (customMode)
                        {
                            modelIdBox.Text = existing.ModelId;
                        }
                        else
                        {
                            selectedProvider = existing.Provider;
                            selectedProviderItem = ResolveBrandAiProviderTemplate(providerItems, selectedProvider);
                        providerCombo.SelectedItem = selectedProviderItem.Provider;
                        ApplyServiceProvider(selectedProviderItem, true);
                    }

                        endpointBox.Text = existing.Endpoint;
                        fullUrlSwitch.IsChecked = IsBrandAiFullUrlEndpoint(existing.Endpoint);
                        nameBox.Text = existing.DisplayName;
                        proxyBox.Text = existing.HttpProxy;
                        apiKeyPassword.Password = existing.GetApiKey();
                        apiKeyTextBox.Text = existing.GetApiKey();
                        ResetBrandAiCapabilityChecks(capabilityChecks, existing.Capabilities);
                        remoteModels.Clear();
                        mappings.Clear();
                        mappings.AddRange(existing.ModelMappings.Select(item => new AiModelMappingConfig(item.DisplayName, item.RequestModel, item.ContextWindow)));
                    }

                    RefreshCapabilities();
                    RefreshMappings();
                },
                submitText,
                async () =>
                {
                    var apiKey = apiKeyPassword.Visibility == Visibility.Visible ? apiKeyPassword.Password : apiKeyTextBox.Text;
                    var modelId = modelIdBox.Text.Trim();
                    var endpoint = NormalizeBrandAiEndpointText(endpointBox.Text, false, fullUrlSwitch.IsChecked == true);
                    var provider = string.IsNullOrWhiteSpace(selectedProvider) ? "自定义模型" : selectedProvider;
                    var missing = GetBrandAiModelMissingFields(endpoint, modelId, apiKey);

                    if (missing.Count > 0)
                    {
                        ShowBrandSimpleDialog("保存 AI 模型", "请先补全：" + string.Join("、", missing), "知道了");
                        return;
                    }

                    var test = await TestBrandAiModelConnectionAsync(provider, endpoint, modelId, apiKey, proxyBox.Text).ConfigureAwait(true);
                    if (!test.Success)
                    {
                        ShowBrandSimpleDialog("连接失败", test.Message, "知道了");
                        return;
                    }

                    SaveBrandAiModel(existing, new CustomAiModelConfig
                    {
                        Id = existing?.Id ?? Guid.NewGuid().ToString("N"),
                        Provider = provider,
                        DisplayName = string.IsNullOrWhiteSpace(nameBox.Text) ? string.Empty : nameBox.Text,
                        ModelId = modelId,
                        Endpoint = endpoint,
                        ApiFormat = "OpenAI",
                        HttpProxy = proxyBox.Text,
                        Capabilities = ReadBrandAiCapabilitySelections(capabilityChecks),
                        ModelMappings = ReadBrandAiModelMappings(mappings, modelId),
                        Enabled = existing?.Enabled ?? true,
                        CreatedAtUtc = existing?.CreatedAtUtc ?? DateTime.UtcNow,
                        UpdatedAtUtc = DateTime.UtcNow
                    }, apiKey, existing != null && string.Equals(existing.Id, _config.AiModels.DefaultCustomModelId, StringComparison.OrdinalIgnoreCase));

                    ShowBrandSimpleDialog("连接成功", "模型连接测试通过，配置已保存。", "知道了");
                });

            var title = existing != null
                ? "编辑模型"
                : customMode ? "自定义模型" : "通过服务商添加";
            return CreateBrandAiDrawerShell(title, body, footer, true, () =>
            {
                _brandAiModelDialogPage = BrandAiModelDialogPage.Home;
                _brandAiModelDrawerEditingId = null;
                _brandAiModelDrawerExpandedProvider = null;
                _brandAiModelDialogEntryProvider = null;
                _brandAiModelDrawerAdvancedOpen = false;
                _brandAiModelDialogCustomMode = false;
                RefreshBrandAiModelDialogContent();
            });
        }

        private UIElement CreateBrandAiDrawerShell(string title, UIElement content, UIElement? footer, bool showBack = false, Action? onBack = null)
        {
            var drawer = new Border
            {
                Padding = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.BrandAiDrawerBackground(_isLightTheme)),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ClipToBounds = true
            };

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            drawer.Child = root;

            var header = new Grid
            {
                Height = 58,
                Margin = new Thickness(0),
                Background = Brushes.Transparent
            };
            header.MouseLeftButtonDown += (sender, args) =>
            {
                if (args.ButtonState == MouseButtonState.Pressed
                    && !IsInsideInteractiveElement(args.OriginalSource as DependencyObject)
                    && _brandAiModelDialogWindow != null)
                {
                    TryDragWindow(_brandAiModelDialogWindow);
                }
            };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = showBack ? new GridLength(44) : new GridLength(0) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            if (showBack && onBack != null)
            {
                var back = CreateBrandBackIconButton(onBack);
                back.Margin = new Thickness(16, 0, 0, 0);
                Grid.SetColumn(back, 0);
                header.Children.Add(back);
            }

            var titleBlock = new TextBlock
            {
                Text = title,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(showBack ? 6 : 18, 0, 0, 0)
            };
            Grid.SetColumn(titleBlock, 1);
            header.Children.Add(titleBlock);
            var close = CreateBrandAiDrawerCloseButton();
            close.Margin = new Thickness(0, 0, 18, 0);
            close.Click += (sender, args) => CloseBrandAiModelDrawer();
            Grid.SetColumn(close, 2);
            header.Children.Add(close);
            header.Children.Add(new Border
            {
                Height = 1,
                Background = new SolidColorBrush(DockPalette.Separator(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Bottom
            });
            Grid.SetColumnSpan(header.Children[header.Children.Count - 1], 3);
            root.Children.Add(header);

            var scroll = CreateLauncherScrollViewer(new Thickness(0));
            scroll.Content = new Border
            {
                Padding = new Thickness(10, 8, 10, 12),
                Child = content
            };
            scroll.Focusable = false;
            scroll.FocusVisualStyle = null;
            Grid.SetRow(scroll, 1);
            root.Children.Add(scroll);

            if (footer != null)
            {
                Grid.SetRow(footer, 2);
                root.Children.Add(footer);
            }

            return drawer;
        }

        private Button CreateBrandAiEntryTile(string text, FrameworkElement icon, Action action, double height, Thickness margin)
        {
            var button = new Button
            {
                Margin = margin,
                Padding = new Thickness(0),
                Height = height,
                MinHeight = height,
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            button.Template = CreateBrandAiProviderCardButtonTemplate();

            var frame = new Border
            {
                Height = height,
                MinHeight = height,
                Padding = new Thickness(12, 4, 12, 4),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.VerticalAlignment = VerticalAlignment.Stretch;

            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var label = new TextBlock
            {
                Text = text,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);

            var arrow = CreateBrandChevron();
            Grid.SetColumn(arrow, 2);
            grid.Children.Add(arrow);

            frame.Child = grid;
            button.Content = frame;
            button.Click += (sender, args) => action();
            button.MouseEnter += (sender, args) =>
            {
                frame.Background = new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme));
                frame.BorderBrush = Brushes.Transparent;
            };
            button.MouseLeave += (sender, args) =>
            {
                frame.Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme));
                frame.BorderBrush = Brushes.Transparent;
            };
            return button;
        }

        private UIElement CreateBrandAiEditDrawerFooter(Action onCancel, Action onReset, string submitText, Func<Task> onSubmit)
        {
            var grid = new Grid
            {
                Height = 60,
                Background = new SolidColorBrush(DockPalette.BrandAiDrawerBackground(_isLightTheme))
            };
            grid.Children.Add(new Border
            {
                Height = 1,
                Background = new SolidColorBrush(DockPalette.BrandTitleSelectorLine(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Top
            });

            var actions = new Grid
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(16, 0, 16, 0)
            };
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var cancel = CreateBrandAiDrawerSecondaryButton("取消", onCancel, 0);
            cancel.Width = double.NaN;
            cancel.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(cancel, 0);
            actions.Children.Add(cancel);

            var reset = CreateBrandAiDrawerSecondaryButton("重置", onReset, 0);
            reset.Width = double.NaN;
            reset.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(reset, 2);
            actions.Children.Add(reset);

            var submit = CreateBrandAiDrawerPrimaryButton(submitText);
            submit.Width = double.NaN;
            submit.HorizontalAlignment = HorizontalAlignment.Stretch;
            submit.Click += async (sender, args) =>
            {
                var originalContent = submit.Content;
                submit.IsEnabled = false;
                submit.Content = "测试中";
                try
                {
                    await onSubmit().ConfigureAwait(true);
                }
                finally
                {
                    if (submit.IsVisible)
                    {
                        submit.Content = originalContent;
                        submit.IsEnabled = true;
                    }
                }
            };
            Grid.SetColumn(submit, 4);
            actions.Children.Add(submit);

            grid.Children.Add(actions);
            return grid;
        }

        private UIElement CreateBrandAiDrawerFooter(string submitText, Action onSubmit, bool showReset = false, Action? onReset = null, bool submitEnabled = true)
        {
            var grid = new Grid
            {
                Height = 56,
                Background = new SolidColorBrush(DockPalette.BrandAiDrawerBackground(_isLightTheme))
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(new Border
            {
                Height = 1,
                Background = new SolidColorBrush(DockPalette.BrandTitleSelectorLine(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Top
            });

            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 18, 0)
            };
            if (showReset)
            {
                actions.Children.Add(CreateBrandAiDrawerSecondaryButton("重置", onReset ?? (() => { }), 260));
            }

            var cancel = CreateBrandAiDrawerSecondaryButton("取消", CloseBrandAiModelDrawer, 68);
            cancel.Margin = new Thickness(showReset ? 8 : 0, 0, 8, 0);
            actions.Children.Add(cancel);
            actions.Children.Add(CreateBrandAiDrawerPrimaryButton(submitText));
            if (actions.Children[actions.Children.Count - 1] is Button submit)
            {
                submit.IsEnabled = submitEnabled;
                submit.Click += (sender, args) => onSubmit();
            }

            Grid.SetColumn(actions, 1);
            grid.Children.Add(actions);
            return grid;
        }

        private Grid CreateBrandAiProviderCollapsedRow()
        {
            var row = new Grid
            {
                Margin = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return row;
        }

        private Grid CreateBrandAiProviderExpandedRow()
        {
            var row = new Grid
            {
                Margin = new Thickness(0),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            return row;
        }

        private UIElement CreateBrandAiProviderAccordionCard(
            BrandAiProviderTemplate provider,
            string selectedProvider,
            BrandAiProviderTemplate selected,
            TextBox modelIdBox,
            TextBox endpointBox,
            TextBox nameBox,
            TextBox proxyBox,
            TextBox apiKeyTextBox,
            PasswordBox apiKeyPassword,
            Action onSubmit)
        {
            var active = string.Equals(provider.Provider, selectedProvider, StringComparison.OrdinalIgnoreCase);
            var stack = new StackPanel();
            stack.Children.Add(CreateBrandAiProviderAccordionButton(provider, selectedProvider));
            if (active)
            {
                var panel = CreateBrandAiAddProviderConfigPanel(selected, modelIdBox, endpointBox, nameBox, proxyBox, apiKeyTextBox, apiKeyPassword, onSubmit);
                if (panel is FrameworkElement element)
                {
                    element.Margin = new Thickness(0, 12, 0, 0);
                }

                stack.Children.Add(panel);
            }

            return new Border
            {
                Margin = new Thickness(2),
                Padding = new Thickness(8, active ? 8 : 7, 8, active ? 8 : 7),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.BrandAiProviderCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(active ? DockPalette.BrandTitleSelectorMenuBorder(_isLightTheme) : DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Child = stack
            };
        }

        private Button CreateBrandAiProviderAccordionButton(BrandAiProviderTemplate provider, string selectedProvider)
        {
            var active = string.Equals(provider.Provider, selectedProvider, StringComparison.OrdinalIgnoreCase);
            var button = new Button
            {
                MinHeight = 20,
                Padding = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null,
                Content = CreateBrandAiProviderAccordionContent(provider, active)
            };
            button.Template = CreateBrandAiProviderCardButtonTemplate();
            button.Click += (sender, args) =>
            {
                if (string.Equals(_brandAiModelDrawerExpandedProvider, provider.Provider, StringComparison.OrdinalIgnoreCase))
                {
                    _brandAiModelDrawerExpandedProvider = null;
                    _brandAiModelDrawerAdvancedOpen = false;
                    RefreshBrandPanelContent();
                }
                else
                {
                    _brandAiModelDrawerExpandedProvider = provider.Provider;
                    _brandAiModelDrawerAdvancedOpen = false;
                    RefreshBrandPanelContent();
                }
            };
            return button;
        }

        private UIElement CreateBrandAiProviderAccordionContent(BrandAiProviderTemplate provider, bool active)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var logo = CreateBrandAiProviderLogo(provider);
            logo.Width = 16;
            logo.Height = 16;
            logo.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(logo, 0);
            grid.Children.Add(logo);

            var label = new TextBlock
            {
                Text = GetBrandAiProviderShortName(provider.Provider),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);

            var arrow = CreateBrandAiProviderChevron(active);
            Grid.SetColumn(arrow, 2);
            grid.Children.Add(arrow);
            return grid;
        }

        private UIElement CreateBrandAiProviderChevron(bool active)
        {
            var color = DockPalette.SecondaryText(_isLightTheme);
            var canvas = new Canvas
            {
                Width = 10,
                Height = 10
            };

            canvas.Children.Add(CreatePath(active ? "M2.5 6.25L5 3.75L7.5 6.25" : "M2.5 3.75L5 6.25L7.5 3.75", color));
            return new Viewbox
            {
                Width = 10,
                Height = 10,
                VerticalAlignment = VerticalAlignment.Center,
                Child = canvas
            };
        }

        private UIElement CreateBrandAiAddProviderConfigPanel(
            BrandAiProviderTemplate provider,
            TextBox modelIdBox,
            TextBox endpointBox,
            TextBox nameBox,
            TextBox proxyBox,
            TextBox apiKeyTextBox,
            PasswordBox apiKeyPassword,
            Action onSubmit)
        {
            var panel = new StackPanel();
            panel.Children.Add(CreateBrandAiLabeledField("模型", modelIdBox, true, null, string.Empty));
            panel.Children.Add(CreateBrandAiLabeledApiKeyField(apiKeyTextBox, apiKeyPassword));
            panel.Children.Add(CreateBrandAiAdvancedSection(nameBox, endpointBox, proxyBox));
            panel.Children.Add(CreateBrandAiProviderCardFooter(onSubmit));
            return panel;
        }

        private UIElement CreateBrandAiProviderCardFooter(Action onSubmit)
        {
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 8, 0, 0)
            };

            var cancel = CreateBrandAiDrawerSecondaryButton("取消", CloseBrandAiModelDrawer, 60);
            cancel.Margin = new Thickness(0, 0, 8, 0);
            actions.Children.Add(cancel);

            var submit = CreateBrandAiDrawerPrimaryButton("提交");
            submit.Width = 60;
            submit.Click += (sender, args) => onSubmit();
            actions.Children.Add(submit);
            return actions;
        }

        private UIElement CreateBrandAiModelModeTabs(string left, string right, Action<int>? onSelected = null)
        {
            var leftButton = CreateBrandAiModelModeTabButton(left);
            var rightButton = CreateBrandAiModelModeTabButton(right);
            var buttons = new[] { leftButton, rightButton };

            void Refresh(int index)
            {
                for (var buttonIndex = 0; buttonIndex < buttons.Length; buttonIndex++)
                {
                    var active = buttonIndex == index;
                    buttons[buttonIndex].Background = active
                        ? new SolidColorBrush(DockPalette.ThemeTrackBackground(_isLightTheme))
                        : Brushes.Transparent;
                    buttons[buttonIndex].Foreground = new SolidColorBrush(active
                        ? DockPalette.Text(_isLightTheme)
                        : DockPalette.SecondaryText(_isLightTheme));
                }
            }

            leftButton.Click += (sender, args) =>
            {
                Refresh(0);
                onSelected?.Invoke(0);
            };
            rightButton.Click += (sender, args) =>
            {
                Refresh(1);
                onSelected?.Invoke(1);
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(leftButton, 0);
            grid.Children.Add(leftButton);
            Grid.SetColumn(rightButton, 2);
            grid.Children.Add(rightButton);
            Refresh(0);

            return new Border
            {
                Height = 32,
                Margin = new Thickness(0, 0, 0, 14),
                Padding = new Thickness(3),
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Child = grid
            };
        }

        private Button CreateBrandAiModelModeTabButton(string text)
        {
            var button = new Button
            {
                Height = 24,
                MinWidth = 0,
                Padding = new Thickness(0),
                Content = text,
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreatePillButtonTemplate(5);
            return button;
        }

        private Button CreateBrandAiInlineTextButton(string text, Func<Task> action)
        {
            var button = new Button
            {
                Height = 24,
                Padding = new Thickness(8, 0, 8, 0),
                Content = text,
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            button.Template = CreatePillButtonTemplate(4);
            button.Click += async (sender, args) =>
            {
                button.IsEnabled = false;
                try
                {
                    await action().ConfigureAwait(true);
                }
                finally
                {
                    button.IsEnabled = true;
                }
            };
            return button;
        }

        private UIElement CreateBrandAiLabeledField(string label, Control input, bool required, UIElement? rightAction, string hint)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
            stack.Children.Add(CreateBrandAiFieldLabel(label, required, rightAction));
            if (input is ComboBox)
            {
                input.HorizontalAlignment = HorizontalAlignment.Stretch;
                stack.Children.Add(input);
            }
            else
            {
                stack.Children.Add(CreateBrandAiInputFrame(input));
            }
            if (!string.IsNullOrWhiteSpace(hint))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = hint,
                    FontSize = 11,
                    Margin = new Thickness(0, 6, 0, 0),
                    Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme)),
                    TextWrapping = TextWrapping.Wrap
                });
            }

            return stack;
        }

        private UIElement CreateBrandAiEndpointField(Control input, CheckBox? fullUrlSwitch)
        {
            return CreateBrandAiEndpointField(input, fullUrlSwitch, null);
        }

        private UIElement CreateBrandAiEndpointField(Control input, CheckBox? fullUrlSwitch, Func<Task>? onProbe)
        {
            var label = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            label.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            label.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            label.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            label.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            label.Children.Add(new TextBlock
            {
                Text = "* API 请求地址",
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            });
            if (onProbe != null)
            {
                var probe = CreateBrandAiInlineTextButton("管理与测速", onProbe);
                Grid.SetColumn(probe, 1);
                label.Children.Add(probe);
            }

            var fullUrlLabel = new TextBlock
            {
                Text = "完整URL",
                FontSize = 11,
                Margin = new Thickness(12, 0, 8, 0),
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(fullUrlLabel, 2);
            label.Children.Add(fullUrlLabel);
            if (fullUrlSwitch != null)
            {
                Grid.SetColumn(fullUrlSwitch, 3);
                label.Children.Add(fullUrlSwitch);
            }

            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 16) };
            stack.Children.Add(label);
            stack.Children.Add(CreateBrandAiInputFrame(input));
            stack.Children.Add(new TextBlock
            {
                Text = "开启后自动补全到请求地址；关闭时保留你输入的 base_url。",
                FontSize = 11,
                Margin = new Thickness(0, 6, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme)),
                TextWrapping = TextWrapping.Wrap
            });
            return stack;
        }

        private UIElement CreateBrandAiModelIdField(
            TextBox input,
            Func<Task> onFetch,
            List<string> remoteModels,
            List<AiModelMappingConfig> mappings)
        {
            var fetch = CreateBrandAiInlineTextButton("获取", onFetch);
            var pick = CreateBrandAiInlineTextButton("⌄", () =>
            {
                ShowBrandAiModelPicker(input, remoteModels, mappings);
                return Task.CompletedTask;
            });
            pick.Width = 28;
            pick.Padding = new Thickness(0);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(input, 0);
            grid.Children.Add(input);
            Grid.SetColumn(fetch, 1);
            grid.Children.Add(fetch);
            Grid.SetColumn(pick, 2);
            grid.Children.Add(pick);
            return CreateBrandAiLabeledField("模型 ID", new ContentControl { Content = grid }, true, null, "支持手动输入；获取会把远端模型写入高级配置的模型映射。");
        }

        private UIElement CreateBrandAiApiKeyLabel(Action onClick)
        {
            var link = new TextBlock
            {
                Text = "获取 API Key",
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.ActiveIcon),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            link.MouseLeftButtonUp += (sender, args) => onClick();
            return CreateBrandAiFieldLabel("API 密钥", true, link);
        }

        private CheckBox CreateBrandAiFullUrlSwitch(bool isChecked)
        {
            var check = new CheckBox
            {
                IsChecked = isChecked,
                Width = 44,
                Height = 24,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            check.Template = CreateBrandAiSmallSwitchTemplate();
            return check;
        }

        private ControlTemplate CreateBrandAiSmallSwitchTemplate()
        {
            var template = new ControlTemplate(typeof(CheckBox));
            var track = new FrameworkElementFactory(typeof(Border));
            track.Name = "SwitchTrack";
            track.SetValue(FrameworkElement.WidthProperty, 36.0);
            track.SetValue(FrameworkElement.HeightProperty, 20.0);
            track.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            track.SetValue(Border.BackgroundProperty, new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)));
            track.SetValue(Border.BorderBrushProperty, new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)));
            track.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            var knob = new FrameworkElementFactory(typeof(Border));
            knob.Name = "SwitchKnob";
            knob.SetValue(FrameworkElement.WidthProperty, 14.0);
            knob.SetValue(FrameworkElement.HeightProperty, 14.0);
            knob.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            knob.SetValue(Border.BackgroundProperty, new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme)));
            knob.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            knob.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            knob.SetValue(FrameworkElement.MarginProperty, new Thickness(3, 0, 3, 0));
            track.AppendChild(knob);
            template.VisualTree = track;

            var on = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            on.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(DockPalette.ActiveIcon), "SwitchTrack"));
            on.Setters.Add(new Setter(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right, "SwitchKnob"));
            on.Setters.Add(new Setter(Border.BackgroundProperty, Brushes.White, "SwitchKnob"));
            template.Triggers.Add(on);
            return template;
        }

        private UIElement CreateBrandAiFieldLabel(string label, bool required, UIElement? rightAction)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var title = new TextBlock
            {
                Text = required ? "* " + label : label,
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(title, 0);
            grid.Children.Add(title);
            if (rightAction != null)
            {
                Grid.SetColumn(rightAction, 1);
                grid.Children.Add(rightAction);
            }

            return grid;
        }

        private UIElement CreateBrandAiLabeledApiKeyField(TextBox visibleTextBox, PasswordBox passwordBox)
        {
            var link = new TextBlock
            {
                Text = "获取 API 密钥",
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            };
            return CreateBrandAiModelApiKeyField(CreateBrandAiFieldLabel("API 密钥", true, link), visibleTextBox, passwordBox, string.Empty);
        }

        private UIElement CreateBrandAiAdvancedSection(
            TextBox proxyBox,
            List<AiModelMappingConfig> mappings,
            StackPanel mappingHost,
            TextBox modelIdBox,
            Action refreshMappings,
            Func<Task> onFetchModels,
            List<string> remoteModels)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            var arrow = new TextBlock
            {
                Text = _brandAiModelDrawerAdvancedOpen ? "⌄" : "›",
                FontSize = 16,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0)
            };
            var body = new StackPanel
            {
                Visibility = _brandAiModelDrawerAdvancedOpen ? Visibility.Visible : Visibility.Collapsed
            };
            body.Children.Add(CreateBrandAiLabeledField("HTTP 代理", proxyBox, false, null, "可选，留空时使用系统网络。"));
            body.Children.Add(CreateBrandAiMappingSection(mappings, mappingHost, modelIdBox, refreshMappings, onFetchModels, remoteModels));

            var toggle = new Button
            {
                Height = 28,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.Arrow,
                Content = CreateBrandAiAdvancedToggleContent(arrow)
            };
            toggle.Template = CreateStretchTransparentButtonTemplate();
            toggle.Click += (sender, args) =>
            {
                var window = _brandAiModelDialogWindow;
                var oldHeight = window?.ActualHeight ?? 0;
                _brandAiModelDrawerAdvancedOpen = !_brandAiModelDrawerAdvancedOpen;
                body.Visibility = _brandAiModelDrawerAdvancedOpen ? Visibility.Visible : Visibility.Collapsed;
                arrow.Text = _brandAiModelDrawerAdvancedOpen ? "⌄" : "›";
                window?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (window == null || oldHeight <= 0 || window.ActualHeight <= 0)
                    {
                        return;
                    }

                    window.Top -= (window.ActualHeight - oldHeight) / 2;
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            };
            stack.Children.Add(toggle);
            stack.Children.Add(new TextBlock
            {
                Text = "仅包含网络代理与模型映射。",
                FontSize = 11,
                Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme)),
                Margin = new Thickness(0, 0, 0, 8)
            });
            stack.Children.Add(body);
            return stack;
        }

        private UIElement CreateBrandAiMappingSection(
            List<AiModelMappingConfig> mappings,
            StackPanel mappingHost,
            TextBox modelIdBox,
            Action refreshMappings,
            Func<Task> onFetchModels,
            List<string> remoteModels)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
            var header = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(new TextBlock
            {
                Text = "模型映射",
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            });
            var fetch = CreateBrandAiInlineTextButton("获取模型列表", onFetchModels);
            Grid.SetColumn(fetch, 1);
            header.Children.Add(fetch);
            var add = CreateBrandAiInlineTextButton("添加模型", () =>
            {
                mappings.Add(new AiModelMappingConfig("新模型", string.Empty, 0));
                refreshMappings();
                return Task.CompletedTask;
            });
            Grid.SetColumn(add, 2);
            header.Children.Add(add);
            stack.Children.Add(header);
            stack.Children.Add(CreateBrandAiMappingHeader());
            stack.Children.Add(mappingHost);
            return stack;
        }

        private UIElement CreateBrandAiMappingHeader()
        {
            var grid = CreateBrandAiMappingGrid();
            grid.Margin = new Thickness(0, 0, 0, 6);
            grid.Children.Add(CreateBrandAiMappingHeaderText("菜单显示名", 0));
            grid.Children.Add(CreateBrandAiMappingHeaderText("实际请求模型", 2));
            grid.Children.Add(CreateBrandAiMappingHeaderText("上下文窗口", 4));
            return grid;
        }

        private TextBlock CreateBrandAiMappingHeaderText(string text, int column)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(block, column);
            return block;
        }

        private Grid CreateBrandAiMappingGrid()
        {
            var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.05, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            return grid;
        }

        private void RefreshBrandAiMappingRows(StackPanel host, List<AiModelMappingConfig> mappings, TextBox modelIdBox, List<string> remoteModels)
        {
            host.Children.Clear();
            if (mappings.Count == 0)
            {
                mappings.Add(new AiModelMappingConfig(modelIdBox.Text, modelIdBox.Text, 0));
            }

            foreach (var mapping in mappings.ToList())
            {
                var row = CreateBrandAiMappingRow(mapping, mappings, modelIdBox, remoteModels, () => RefreshBrandAiMappingRows(host, mappings, modelIdBox, remoteModels));
                host.Children.Add(row);
            }
        }

        private UIElement CreateBrandAiMappingRow(
            AiModelMappingConfig mapping,
            List<AiModelMappingConfig> mappings,
            TextBox modelIdBox,
            List<string> remoteModels,
            Action refresh)
        {
            var grid = CreateBrandAiMappingGrid();
            grid.Margin = new Thickness(0, 0, 0, 8);
            var display = CreateBrandAiModelTextBox(mapping.DisplayName, "菜单显示名");
            var request = CreateBrandAiModelTextBox(mapping.RequestModel, "实际请求模型");
            var context = CreateBrandAiModelTextBox(mapping.ContextWindow > 0 ? mapping.ContextWindow.ToString() : string.Empty, "0");
            display.TextChanged += (sender, args) => mapping.DisplayName = display.Text;
            request.TextChanged += (sender, args) => mapping.RequestModel = request.Text;
            request.MouseDoubleClick += (sender, args) => modelIdBox.Text = request.Text;
            context.TextChanged += (sender, args) =>
            {
                if (int.TryParse(context.Text.Trim(), out var value))
                {
                    mapping.ContextWindow = Math.Max(0, value);
                }
            };
            var displayFrame = CreateBrandAiInputFrame(display);
            Grid.SetColumn(displayFrame, 0);
            grid.Children.Add(displayFrame);
            var requestFrame = CreateBrandAiInputFrame(request);
            var requestField = CreateBrandAiMappingRequestField(requestFrame, request, remoteModels, mapping);
            Grid.SetColumn(requestField, 2);
            grid.Children.Add(requestField);
            var contextFrame = CreateBrandAiInputFrame(context);
            Grid.SetColumn(contextFrame, 4);
            grid.Children.Add(contextFrame);
            var remove = CreateBrandAiModelInlineIconButton(BrandMenuIconKind.Remove, "删除", () =>
            {
                mappings.Remove(mapping);
                refresh();
            }, danger: true);
            Grid.SetColumn(remove, 5);
            grid.Children.Add(remove);
            return grid;
        }

        private UIElement CreateBrandAiMappingRequestField(Border requestFrame, TextBox request, List<string> remoteModels, AiModelMappingConfig mapping)
        {
            var button = CreateBrandAiInlineTextButton("⌄", () =>
            {
                ShowBrandAiMappingRequestPicker(request, remoteModels, mapping);
                return Task.CompletedTask;
            });
            button.Width = 28;
            button.Padding = new Thickness(0);
            button.Visibility = remoteModels.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(requestFrame, 0);
            grid.Children.Add(requestFrame);
            Grid.SetColumn(button, 1);
            grid.Children.Add(button);
            return grid;
        }

        private void ShowBrandAiModelPicker(TextBox modelIdBox, List<string> remoteModels, List<AiModelMappingConfig> mappings)
        {
            var menu = CreateBrandAiModelPickerMenu(
                remoteModels,
                mappings.Select(item => item.RequestModel),
                value => modelIdBox.Text = value);
            menu.PlacementTarget = modelIdBox;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        private void ShowBrandAiMappingRequestPicker(TextBox requestBox, List<string> remoteModels, AiModelMappingConfig mapping)
        {
            var menu = CreateBrandAiModelPickerMenu(remoteModels, Array.Empty<string>(), value =>
            {
                requestBox.Text = value;
                mapping.RequestModel = value;
            });
            menu.PlacementTarget = requestBox;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }

        private ContextMenu CreateBrandAiModelPickerMenu(IEnumerable<string> remoteModels, IEnumerable<string> mappedModels, Action<string> onSelected)
        {
            var menu = CreateBrandAiSmallMenu();
            var addedRemote = AddBrandAiModelPickerGroup(menu, "云端获取", remoteModels, onSelected);
            if (addedRemote && mappedModels.Any(item => !string.IsNullOrWhiteSpace(item)))
            {
                menu.Items.Add(new Separator { Style = CreateLauncherMenuSeparatorStyle() });
            }

            AddBrandAiModelPickerGroup(menu, "映射模型", mappedModels, onSelected);
            if (menu.Items.Count == 0)
            {
                menu.Items.Add(CreateBrandAiTextMenuItem("暂无可选模型", null));
            }

            return menu;
        }

        private bool AddBrandAiModelPickerGroup(ContextMenu menu, string title, IEnumerable<string> values, Action<string> onSelected)
        {
            var list = values
                .Where(item => !string.IsNullOrWhiteSpace(item))
                .Select(item => item.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (list.Count == 0)
            {
                return false;
            }

            menu.Items.Add(CreateBrandAiMenuCaption(title));
            foreach (var value in list)
            {
                menu.Items.Add(CreateBrandAiTextMenuItem(value, () => onSelected(value)));
            }

            return true;
        }

        private ContextMenu CreateBrandAiSmallMenu()
        {
            var menu = new ContextMenu
            {
                Padding = new Thickness(6),
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Placement = PlacementMode.Bottom,
                StaysOpen = false
            };
            menu.Template = CreateLauncherContextMenuTemplate(_isLightTheme);
            menu.ItemContainerStyle = CreateLauncherMenuItemStyle();
            return menu;
        }

        private UIElement CreateBrandAiMenuCaption(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme)),
                Margin = new Thickness(8, 4, 8, 4)
            };
        }

        private MenuItem CreateBrandAiTextMenuItem(string text, Action? onClick)
        {
            var item = new MenuItem
            {
                Header = new TextBlock
                {
                    Text = text,
                    Width = 168,
                    Height = 28,
                    FontSize = 12,
                    Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                },
                Height = 30,
                Padding = new Thickness(0),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Background = Brushes.Transparent,
                IsEnabled = onClick != null
            };
            if (onClick != null)
            {
                item.Click += (sender, args) => onClick();
            }

            return item;
        }

        private Dictionary<string, CheckBox> CreateBrandAiCapabilityChecks(IReadOnlyList<string> selected)
        {
            var selectedSet = new HashSet<string>((selected ?? Array.Empty<string>()).Select(AiModelCapabilities.Normalize), StringComparer.OrdinalIgnoreCase);
            if (selectedSet.Count == 0)
            {
                selectedSet.Add(AiModelCapabilities.TextTranslate);
            }

            return AiModelCapabilities.All.ToDictionary(
                item => item,
                item => new CheckBox
                {
                    Content = GetBrandAiCapabilityLabel(item),
                    IsChecked = selectedSet.Contains(item),
                    FontSize = 12,
                    Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                    Margin = new Thickness(0, 0, 10, 8),
                    Cursor = System.Windows.Input.Cursors.Arrow
                },
                StringComparer.OrdinalIgnoreCase);
        }

        private UIElement CreateBrandAiCapabilitySection(Dictionary<string, CheckBox> checks)
        {
            var panel = new WrapPanel { Margin = new Thickness(0, 6, 0, 2) };
            foreach (var check in checks.Values)
            {
                panel.Children.Add(check);
            }

            return CreateBrandAiLabeledField("模型能力", new ContentControl { Content = panel }, false, null, "用于在不同工具中按能力筛选模型。");
        }

        private UIElement CreateBrandAiCapabilitySelector(Dictionary<string, CheckBox> checks)
        {
            var chipHost = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            foreach (var check in checks.Values)
            {
                check.Tag = chipHost;
                check.Checked += (sender, args) => RefreshBrandAiCapabilitySummary(checks);
                check.Unchecked += (sender, args) => RefreshBrandAiCapabilitySummary(checks);
            }

            var arrow = new TextBlock
            {
                Text = "⌄",
                FontSize = 14,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(chipHost, 0);
            grid.Children.Add(chipHost);
            Grid.SetColumn(arrow, 1);
            grid.Children.Add(arrow);

            var button = new Button
            {
                Height = 28,
                Padding = new Thickness(0),
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                Content = grid,
                FocusVisualStyle = null,
                Tag = chipHost
            };
            button.Template = CreateStretchTransparentButtonTemplate();
            button.ContextMenu = CreateBrandAiCapabilityMenu(checks, button);
            button.Click += (sender, args) =>
            {
                button.ContextMenu.PlacementTarget = button;
                button.ContextMenu.Placement = PlacementMode.Bottom;
                button.ContextMenu.IsOpen = true;
            };
            return CreateBrandAiLabeledField("模型能力", new ContentControl { Content = button }, false, null, string.Empty);
        }

        private ContextMenu CreateBrandAiCapabilityMenu(Dictionary<string, CheckBox> checks, Button owner)
        {
            var menu = CreateBrandAiSmallMenu();
            menu.StaysOpen = true;
            foreach (var item in checks)
            {
                var check = item.Value;
                menu.Items.Add(CreateBrandAiCapabilityMenuItem(item.Key, checks));
            }

            return menu;
        }

        private MenuItem CreateBrandAiCapabilityMenuItem(string capability, Dictionary<string, CheckBox> checks)
        {
            var mark = new TextBlock
            {
                Text = checks[capability].IsChecked == true ? "✓" : string.Empty,
                Width = 16,
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.ActiveIcon),
                VerticalAlignment = VerticalAlignment.Center
            };
            var header = new Grid { Width = 138, Height = 28 };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.Children.Add(mark);
            var label = new TextBlock
            {
                Text = GetBrandAiCapabilityLabel(capability),
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(label, 1);
            header.Children.Add(label);

            var item = new MenuItem
            {
                Header = header,
                Height = 30,
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                StaysOpenOnClick = true
            };
            item.Click += (sender, args) =>
            {
                checks[capability].IsChecked = checks[capability].IsChecked != true;
                mark.Text = checks[capability].IsChecked == true ? "✓" : string.Empty;
                RefreshBrandAiCapabilitySummary(checks);
            };
            item.Template = CreateLauncherMenuItemTemplate(_isLightTheme);
            item.StaysOpenOnClick = true;
            return item;
        }

        private Border CreateBrandAiCapabilityChip(string text)
        {
            return new Border
            {
                Margin = new Thickness(0, 2, 5, 2),
                Padding = new Thickness(6, 1, 6, 1),
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(DockPalette.ThemeTrackBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = text,
                    FontSize = 11,
                    Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        private void RefreshBrandAiCapabilitySummary(Dictionary<string, CheckBox> checks)
        {
            var host = checks.Values.Select(item => item.Tag).OfType<WrapPanel>().FirstOrDefault();
            if (host == null)
            {
                return;
            }

            host.Children.Clear();
            var selected = checks
                .Where(item => item.Value.IsChecked == true)
                .Select(item => GetBrandAiCapabilityLabel(item.Key))
                .ToList();
            if (selected.Count == 0)
            {
                selected.Add("文字翻译");
            }

            foreach (var text in selected)
            {
                host.Children.Add(CreateBrandAiCapabilityChip(text));
            }
        }

        private static List<string> ReadBrandAiCapabilitySelections(Dictionary<string, CheckBox> checks)
        {
            var values = checks
                .Where(item => item.Value.IsChecked == true)
                .Select(item => item.Key)
                .ToList();
            if (values.Count == 0)
            {
                values.Add(AiModelCapabilities.TextTranslate);
            }

            return values;
        }

        private static List<AiModelMappingConfig> ReadBrandAiModelMappings(List<AiModelMappingConfig> mappings, string modelId)
        {
            var values = mappings
                .Select(item => new AiModelMappingConfig(item.DisplayName, item.RequestModel, item.ContextWindow))
                .ToList();
            var primary = (modelId ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(primary)
                && !values.Any(item => string.Equals(item.RequestModel, primary, StringComparison.OrdinalIgnoreCase)))
            {
                values.Insert(0, new AiModelMappingConfig(primary, primary, 0));
            }

            return values;
        }

        private static List<AiModelMappingConfig> CreateBrandAiDefaultMappings(BrandAiProviderTemplate provider, string selectedModel)
        {
            return GetBrandAiProviderModelOptions(provider, selectedModel)
                .Select(item => new AiModelMappingConfig(item, item, 0))
                .ToList();
        }

        private async Task ProbeBrandAiEndpointAsync(string endpoint, string proxy)
        {
            try
            {
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12)))
                {
                    var ms = await OpenAICompatibleTranslationClient.ProbeEndpointAsync(endpoint, proxy, timeout.Token).ConfigureAwait(true);
                    ShowBrandSimpleDialog("链路测速", "请求地址可访问，耗时 " + ms + " ms。", "知道了");
                }
            }
            catch (Exception ex)
            {
                ShowBrandSimpleDialog("链路测速失败", NormalizeBrandAiDialogMessage(ex.Message), "知道了");
            }
        }

        private async Task FetchBrandAiModelsAsync(
            string endpoint,
            string apiKey,
            string proxy,
            List<string> remoteModels,
            List<AiModelMappingConfig> mappings,
            TextBox modelIdBox,
            Action refreshMappings)
        {
            try
            {
                using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
                {
                    var models = await OpenAICompatibleTranslationClient.FetchModelsAsync(new SmartTranslateOptions
                    {
                        Endpoint = endpoint,
                        ApiKey = apiKey,
                        HttpProxy = proxy
                    }, timeout.Token).ConfigureAwait(true);
                    remoteModels.Clear();
                    foreach (var model in models)
                    {
                        if (!remoteModels.Any(item => string.Equals(item, model, StringComparison.OrdinalIgnoreCase)))
                        {
                            remoteModels.Add(model);
                        }

                        if (!mappings.Any(item => string.Equals(item.RequestModel, model, StringComparison.OrdinalIgnoreCase)))
                        {
                            mappings.Add(new AiModelMappingConfig(model, model, 0));
                        }
                    }

                    if (string.IsNullOrWhiteSpace(modelIdBox.Text) && models.Count > 0)
                    {
                        modelIdBox.Text = models[0];
                    }

                    refreshMappings();
                    ShowBrandSimpleDialog("获取模型列表", models.Count == 0 ? "接口未返回模型列表。" : "已获取 " + models.Count + " 个模型。", "知道了");
                }
            }
            catch (Exception ex)
            {
                ShowBrandSimpleDialog("获取模型列表失败", NormalizeBrandAiDialogMessage(ex.Message), "知道了");
            }
        }

        private void OpenBrandAiApiKeyPage(string provider, string endpoint)
        {
            var url = GetBrandAiApiKeyUrl(provider, endpoint);
            if (string.IsNullOrWhiteSpace(url))
            {
                ShowBrandSimpleDialog("获取 API Key", "请先填写请求地址。", "知道了");
                return;
            }

            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }

        private static string NormalizeBrandAiDialogMessage(string message)
        {
            var text = (message ?? string.Empty).Trim();
            return text.Length > 220 ? text.Substring(0, 220) + "..." : (string.IsNullOrWhiteSpace(text) ? "操作失败，请检查配置。" : text);
        }

        private static void ResetBrandAiCapabilityChecks(Dictionary<string, CheckBox> checks, IReadOnlyList<string> selected)
        {
            var selectedSet = new HashSet<string>((selected ?? Array.Empty<string>()).Select(AiModelCapabilities.Normalize), StringComparer.OrdinalIgnoreCase);
            if (selectedSet.Count == 0)
            {
                selectedSet.Add(AiModelCapabilities.TextTranslate);
            }

            foreach (var item in checks)
            {
                item.Value.IsChecked = selectedSet.Contains(item.Key);
            }
        }

        private static string GetBrandAiCapabilityLabel(string capability)
        {
            switch (AiModelCapabilities.Normalize(capability))
            {
                case AiModelCapabilities.VisionOcr:
                    return "视觉 OCR";
                case AiModelCapabilities.TextToImage:
                    return "文生图";
                case AiModelCapabilities.ImageToImage:
                    return "图生图";
                case AiModelCapabilities.ImageEdit:
                    return "图片编辑";
                case AiModelCapabilities.BackgroundRemoval:
                    return "智能抠图";
                case AiModelCapabilities.ImageUpscale:
                    return "超分放大";
                case AiModelCapabilities.Vectorize:
                    return "矢量化";
                default:
                    return "文字翻译";
            }
        }

        private UIElement CreateBrandAiAdvancedSection(TextBox nameBox, TextBox endpointBox, TextBox proxyBox)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            stack.Children.Add(CreateBrandAiLabeledField("模型展示名称", nameBox, false, null, "在模型列表中展示的名称，未设置时默认显示 Model ID。"));
            stack.Children.Add(CreateBrandAiLabeledField("自定义请求地址", endpointBox, true, null, "填写服务商兼容接口地址。"));
            stack.Children.Add(CreateBrandAiLabeledField("HTTP 代理", proxyBox, false, null, "可选，留空时使用系统网络。"));
            return stack;
        }

        private UIElement CreateBrandAiAdvancedToggleContent(TextBlock arrow)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(arrow, 0);
            grid.Children.Add(arrow);
            var text = new TextBlock
            {
                Text = "高级配置",
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            return grid;
        }

        private PasswordBox CreateBrandAiPasswordBox(string password, string placeholder)
        {
            var box = new PasswordBox
            {
                Password = password ?? string.Empty,
                FontSize = 13,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            box.Template = CreateBrandAiPasswordBoxTemplate(placeholder);
            return box;
        }

        private UIElement CreateBrandAiModelEditorDrawerLegacy()
        {
            var existing = GetBrandAiModelDrawerEditingModel();
            var editing = existing != null;
            var providerItems = CreateBrandAiProviderTemplates();
            var defaultProvider = providerItems.FirstOrDefault();
            var model = existing == null
                ? new CustomAiModelConfig()
                : new CustomAiModelConfig
                {
                    Id = existing.Id,
                    Provider = existing.Provider,
                    DisplayName = existing.DisplayName,
                    ModelId = existing.ModelId,
                    Endpoint = existing.Endpoint,
                    ApiFormat = "OpenAI",
                    HttpProxy = existing.HttpProxy,
                    Enabled = existing.Enabled,
                    CreatedAtUtc = existing.CreatedAtUtc,
                    UpdatedAtUtc = existing.UpdatedAtUtc
                };
            model.SetApiKey(existing == null ? string.Empty : existing.GetApiKey());
            var selectedProvider = string.IsNullOrWhiteSpace(model.Provider)
                ? defaultProvider?.Provider ?? "OpenAI"
                : model.Provider;

            var drawer = new Border
            {
                Padding = new Thickness(24, 14, 24, 22),
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                CornerRadius = new CornerRadius(0, 0, 8, 8),
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            drawer.Child = root;

            var header = new Grid { Margin = new Thickness(0, 0, 0, 42) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var close = CreateBrandAiDrawerCloseButton();
            close.Click += (sender, args) => CloseBrandAiModelDrawer();
            Grid.SetColumn(close, 2);
            header.Children.Add(close);
            root.Children.Add(header);

            var formScroll = new ScrollViewer
            {
                Focusable = false,
                FocusVisualStyle = null,
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            Grid.SetRow(formScroll, 1);
            root.Children.Add(formScroll);

            var formGrid = new Grid();
            formGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            formGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            formGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            formScroll.Content = formGrid;

            var modelIcon = CreateBrandAiDrawerModelIcon();
            Grid.SetColumn(modelIcon, 0);
            formGrid.Children.Add(modelIcon);

            var form = new StackPanel();
            Grid.SetColumn(form, 2);
            formGrid.Children.Add(form);

            var modelIdBox = CreateBrandAiModelTextBox(model.ModelId, "模型 ID *");
            var nameBox = CreateBrandAiModelTextBox(model.DisplayName, "模型名称 *");
            var endpointBox = CreateBrandAiModelTextBox(model.Endpoint, "API 地址 *");
            var proxyBox = CreateBrandAiModelTextBox(model.HttpProxy, "HTTP 代理");
            var apiKeyTextBox = CreateBrandAiModelTextBox(model.GetApiKey(), "API 密钥 *");
            var apiKeyPassword = new PasswordBox
            {
                Password = model.GetApiKey(),
                FontSize = 14,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            apiKeyPassword.Template = CreateBrandAiPasswordBoxTemplate("API 密钥 *");

            var providerButton = CreateBrandAiProviderSelectorButton(selectedProvider, providerItems, (selected, usePreset) =>
            {
                selectedProvider = selected.Provider;
                model.Provider = selected.Provider;
                if (usePreset)
                {
                    ApplyBrandAiProviderTemplate(providerItems, selected.Provider, modelIdBox, nameBox, endpointBox, false);
                }
            });
            Grid.SetColumn(providerButton, 0);
            header.Children.Add(providerButton);

            var twoColumn = new Grid { Margin = new Thickness(0, 0, 0, 22) };
            twoColumn.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            twoColumn.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            twoColumn.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var modelIdField = CreateBrandAiModelField(modelIdBox, "填写服务商提供的模型标识");
            Grid.SetColumn(modelIdField, 0);
            twoColumn.Children.Add(modelIdField);
            var nameField = CreateBrandAiModelField(nameBox, "显示在 Moyu.Cdr 中的模型名称");
            Grid.SetColumn(nameField, 2);
            twoColumn.Children.Add(nameField);
            form.Children.Add(twoColumn);

            form.Children.Add(CreateBrandAiModelField(endpointBox, "填写当前供应商的兼容接口地址"));
            form.Children.Add(CreateBrandAiModelApiKeyField(apiKeyTextBox, apiKeyPassword, "本地加密保存，仅用于模型请求"));
            form.Children.Add(CreateBrandAiModelField(proxyBox, "可选，留空时使用系统网络"));

            ApplyBrandAiProviderTemplate(providerItems, selectedProvider, modelIdBox, nameBox, endpointBox, editing);

            var actions = new Grid
            {
                Margin = new Thickness(0, 22, 0, 0)
            };
            Grid.SetRow(actions, 2);
            root.Children.Add(actions);

            var save = CreateBrandAiDrawerPrimaryButton(editing ? "确定保存" : "确定添加");
            save.HorizontalAlignment = HorizontalAlignment.Right;
            save.Click += (sender, args) =>
            {
                var apiKey = apiKeyPassword.Visibility == Visibility.Visible ? apiKeyPassword.Password : apiKeyTextBox.Text;
                var missing = GetBrandAiModelMissingFields(endpointBox.Text, modelIdBox.Text, apiKey);
                if (missing.Count > 0)
                {
                    ShowBrandSimpleDialog("保存 AI 模型", "请先补全：" + string.Join("、", missing), "知道了");
                    return;
                }

                SaveBrandAiModel(existing, new CustomAiModelConfig
                {
                    Id = editing ? existing!.Id : Guid.NewGuid().ToString("N"),
                    Provider = selectedProvider,
                        DisplayName = nameBox.Text,
                        ModelId = modelIdBox.Text,
                        Endpoint = endpointBox.Text,
                        ApiFormat = "OpenAI",
                        HttpProxy = proxyBox.Text,
                    Enabled = editing ? existing!.Enabled : true,
                    CreatedAtUtc = editing ? existing!.CreatedAtUtc : DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                }, apiKey, !editing || string.Equals(existing!.Id, _config.AiModels.DefaultCustomModelId, StringComparison.OrdinalIgnoreCase));
            };
            actions.Children.Add(save);

            return drawer;
        }

        private void SaveBrandAiModel(CustomAiModelConfig? existing, CustomAiModelConfig next, string apiKey, bool setDefault)
        {
            next.SetApiKey(apiKey);
            next.Normalize();
            if (existing == null)
            {
                _config.AiModels.CustomModels.Add(next);
            }
            else
            {
                existing.Provider = next.Provider;
                existing.DisplayName = next.DisplayName;
                existing.ModelId = next.ModelId;
                existing.Endpoint = next.Endpoint;
                existing.ApiFormat = next.ApiFormat;
                existing.HttpProxy = next.HttpProxy;
                existing.Capabilities = new List<string>(next.Capabilities);
                existing.ModelMappings = new List<AiModelMappingConfig>(next.ModelMappings);
                existing.Enabled = next.Enabled;
                existing.UpdatedAtUtc = DateTime.UtcNow;
                existing.SetApiKey(apiKey);
            }

            if (setDefault)
            {
                _config.AiModels.DefaultModelSource = AiModelsConfig.CustomSource;
                _config.AiModels.DefaultCustomModelId = existing == null ? next.Id : existing.Id;
            }

            SaveConfig();
            CloseBrandAiModelDrawer();
            RefreshBrandPanelContent();
        }

        private static async Task<SmartTranslateConnectionTestResult> TestBrandAiModelConnectionAsync(
            string provider,
            string endpoint,
            string modelId,
            string apiKey,
            string httpProxy)
        {
            using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
            {
                var service = new SmartTranslateConnectionTestService(new OpenAICompatibleTranslationClient());
                return await service.TestAsync(new SmartTranslateOptions
                {
                    Provider = (provider ?? string.Empty).Trim(),
                    Endpoint = (endpoint ?? string.Empty).Trim(),
                    Model = (modelId ?? string.Empty).Trim(),
                    ApiKey = (apiKey ?? string.Empty).Trim(),
                    ApiFormat = "OpenAI",
                    HttpProxy = (httpProxy ?? string.Empty).Trim()
                }, timeout.Token).ConfigureAwait(false);
            }
        }

        private Button CreateBrandAiDrawerCloseButton()
        {
            var button = new Button
            {
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                Content = new TextBlock
                {
                    Text = "×",
                    FontSize = 24,
                    FontWeight = FontWeights.Normal,
                    Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                },
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.Arrow,
                ToolTip = "关闭"
            };
            button.Template = CreateBrandBackIconButtonTemplate();
            return button;
        }

        private Button CreateBrandAiDrawerPrimaryButton(string text)
        {
            var button = new Button
            {
                Width = 64,
                Height = 30,
                Padding = new Thickness(0),
                Content = text,
                Background = new SolidColorBrush(DockPalette.DrawerPrimaryButtonBackground(_isLightTheme)),
                Foreground = new SolidColorBrush(DockPalette.DrawerPrimaryButtonText(_isLightTheme)),
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreatePillButtonTemplate(4);
            return button;
        }

        private Button CreateBrandAiDrawerSecondaryButton(string text, Action action, double width)
        {
            var button = new Button
            {
                Width = width,
                Height = 30,
                Padding = new Thickness(0),
                Content = text,
                Background = new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme)),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreatePillButtonTemplate(4);
            button.Click += (sender, args) => action();
            return button;
        }

        private UIElement CreateBrandAiDrawerModelIcon()
        {
            var icon = CreateBrandMenuIcon(BrandMenuIconKind.Layout, DockPalette.SecondaryText(_isLightTheme));
            icon.Width = 34;
            icon.Height = 34;
            return new Border
            {
                Width = 40,
                Height = 52,
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Child = icon
            };
        }

        private Button CreateBrandAiProviderSelectorButton(
            string selectedProvider,
            List<BrandAiProviderTemplate> providers,
            Action<BrandAiProviderTemplate, bool> onSelected)
        {
            var button = new Button
            {
                Width = 136,
                Height = 32,
                Padding = new Thickness(0),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null,
                ToolTip = selectedProvider
            };
            button.Template = CreatePillButtonTemplate(4);
            UpdateBrandAiProviderSelectorButtonContent(button);

            var menu = CreateBrandAiProviderSelectorMenu(providers, (selected, usePreset) =>
            {
                button.ToolTip = selected.Provider;
                onSelected(selected, usePreset);
            });
            button.ContextMenu = menu;
            button.Click += (sender, args) =>
            {
                button.ContextMenu.PlacementTarget = button;
                button.ContextMenu.Placement = PlacementMode.Bottom;
                button.ContextMenu.IsOpen = true;
            };
            return button;
        }

        private void UpdateBrandAiProviderSelectorButtonContent(Button button)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(new TextBlock
            {
                Text = "选择接入模板",
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                Margin = new Thickness(12, 0, 8, 0),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            });
            var arrow = new TextBlock
            {
                Text = "⌄",
                FontSize = 15,
                FontWeight = FontWeights.Normal,
                Margin = new Thickness(0, 0, 10, 1),
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(arrow, 1);
            grid.Children.Add(arrow);
            button.Content = grid;
        }

        private ContextMenu CreateBrandAiProviderSelectorMenu(
            List<BrandAiProviderTemplate> providers,
            Action<BrandAiProviderTemplate, bool> onSelected)
        {
            var menu = new ContextMenu
            {
                Padding = new Thickness(6),
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Placement = PlacementMode.Bottom,
                StaysOpen = false
            };
            menu.Template = CreateLauncherContextMenuTemplate(_isLightTheme);
            menu.ItemContainerStyle = CreateLauncherMenuItemStyle();

            foreach (var provider in providers)
            {
                var root = new MenuItem
                {
                    Header = CreateBrandAiProviderMenuHeader(provider, true),
                    Padding = new Thickness(8, 0, 8, 0),
                    Height = 36,
                    Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                    Background = Brushes.Transparent
                };
                root.Items.Add(CreateBrandAiProviderModelMenuItem("套用推荐参数", provider, true, onSelected));
                root.Items.Add(CreateBrandAiProviderModelMenuItem("保留当前填写", provider, false, onSelected));
                menu.Items.Add(root);
            }

            return menu;
        }

        private MenuItem CreateBrandAiProviderModelMenuItem(
            string title,
            BrandAiProviderTemplate provider,
            bool usePreset,
            Action<BrandAiProviderTemplate, bool> onSelected)
        {
            var item = new MenuItem
            {
                Header = CreateBrandAiProviderMenuHeader(provider, false, title),
                Padding = new Thickness(8, 0, 8, 0),
                Height = 36,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Background = Brushes.Transparent
            };
            item.Click += (sender, args) =>
            {
                onSelected(provider, usePreset);
                args.Handled = true;
            };
            return item;
        }

        private UIElement CreateBrandAiProviderMenuHeader(BrandAiProviderTemplate provider, bool root, string? titleOverride = null)
        {
            var grid = new Grid { MinWidth = root ? 130 : 140 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (root)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            }

            var logo = CreateBrandAiProviderLogo(provider);
            logo.Width = 20;
            logo.Height = 20;
            logo.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(logo, 0);
            grid.Children.Add(logo);

            var label = new TextBlock
            {
                Text = titleOverride ?? GetBrandAiProviderShortName(provider.Provider),
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);

            if (root)
            {
                var arrow = new TextBlock
                {
                    Text = "›",
                    FontSize = 18,
                    FontWeight = FontWeights.Normal,
                    Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(arrow, 2);
                grid.Children.Add(arrow);
            }

            return grid;
        }

        private FrameworkElement CreateBrandAiProviderLogo(BrandAiProviderTemplate provider)
        {
            return CreateBrandAiTileLogo(GetBrandAiProviderIconName(provider.Provider), GetBrandAiProviderAccentColor(provider.Provider));
        }

        private Border CreateBrandAiTileLogo(string iconName, Color color)
        {
            var icon = CreateIconParkIcon(iconName, color, 14, false, 3);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.VerticalAlignment = VerticalAlignment.Center;

            return new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Child = icon
            };
        }

        private Color GetBrandAiProviderAccentColor(string provider)
        {
            if (provider.IndexOf("DeepSeek", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(68, 142, 255);
            }

            if (provider.IndexOf("MiniMax", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(109, 92, 255);
            }

            if (provider.IndexOf("Doubao", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("BytePlus", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(255, 122, 24);
            }

            if (provider.IndexOf("Tencent", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("Hunyuan", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("腾讯云", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(37, 99, 235);
            }

            if (provider.IndexOf("Kimi", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(230, 230, 230);
            }

            if (provider.IndexOf("Qwen", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("Z.ai", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("GLM", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(88, 104, 255);
            }

            if (provider.IndexOf("MiMo", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(85, 124, 255);
            }

            if (provider.IndexOf("LongCat", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(255, 111, 30);
            }

            if (provider.IndexOf("ERNIE", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(79, 120, 255);
            }

            if (provider.IndexOf("SiliconFlow", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(0, 160, 255);
            }

            if (provider.IndexOf("MoArk", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("模力方舟", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(46, 134, 222);
            }

            if (provider.IndexOf("PPIO", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(0, 173, 181);
            }

            if (provider.IndexOf("OpenAI", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(16, 163, 127);
            }

            if (provider.IndexOf("Google", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(66, 133, 244);
            }

            if (provider.IndexOf("xAI", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return Color.FromRgb(230, 230, 230);
            }

            return DockPalette.MenuIcon(_isLightTheme);
        }

        private static string GetBrandAiProviderIconName(string provider)
        {
            if (provider.IndexOf("DeepSeek", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Magic";
            }

            if (provider.IndexOf("MiniMax", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Text";
            }

            if (provider.IndexOf("Doubao", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("GLM", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("xAI", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Robot";
            }

            if (provider.IndexOf("Tencent", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("Hunyuan", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("腾讯云", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Cloud";
            }

            if (provider.IndexOf("Kimi", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("Qwen", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("OpenAI", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("Google", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Text";
            }

            if (provider.IndexOf("SiliconFlow", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("ERNIE", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Application";
            }

            if (provider.IndexOf("MoArk", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("模力方舟", StringComparison.OrdinalIgnoreCase) >= 0
                || provider.IndexOf("PPIO", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Application";
            }

            return "Setting";
        }

        private static string GetBrandAiApiKeyUrl(string provider, string endpoint)
        {
            var text = (provider ?? string.Empty).Trim();
            if (text.IndexOf("DeepSeek", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "https://platform.deepseek.com/api_keys";
            }

            if (text.IndexOf("MiniMax", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "https://platform.minimaxi.com/user-center/basic-information/interface-key";
            }

            if (text.IndexOf("Kimi", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "https://platform.moonshot.cn/console/api-keys";
            }

            if (text.IndexOf("GLM", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "https://bigmodel.cn/usercenter/proj-mgmt/apikeys";
            }

            if (text.IndexOf("Qwen", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "https://bailian.console.aliyun.com/";
            }

            if (text.IndexOf("OpenAI", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "https://platform.openai.com/api-keys";
            }

            if (text.IndexOf("Google", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "https://aistudio.google.com/apikey";
            }

            if (text.IndexOf("xAI", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "https://console.x.ai/";
            }

            if (Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
            {
                return uri.Scheme + "://" + uri.Host + "/";
            }

            return string.Empty;
        }


        private static string GetBrandAiProviderShortName(string provider)
        {
            var text = string.IsNullOrWhiteSpace(provider) ? "OpenAI" : provider.Trim();
            var index = text.IndexOf('（');
            return index > 0 ? text.Substring(0, index) : text;
        }

        private static void ApplyBrandAiProviderTemplate(
            List<BrandAiProviderTemplate> providers,
            string provider,
            TextBox modelIdBox,
            TextBox nameBox,
            TextBox endpointBox,
            bool keepExistingValues)
        {
            var selected = providers.FirstOrDefault(item => string.Equals(item.Provider, provider, StringComparison.OrdinalIgnoreCase));
            if (selected == null)
            {
                return;
            }

            if (!keepExistingValues || string.IsNullOrWhiteSpace(modelIdBox.Text))
            {
                modelIdBox.Text = selected.ModelId;
            }

            if (!keepExistingValues || string.IsNullOrWhiteSpace(nameBox.Text))
            {
                nameBox.Text = selected.DisplayName;
            }

            if (!keepExistingValues || string.IsNullOrWhiteSpace(endpointBox.Text))
            {
                endpointBox.Text = selected.Endpoint;
            }
        }

        private static void ApplyBrandAiProviderTemplate(
            List<BrandAiProviderTemplate> providers,
            string provider,
            ComboBox modelIdCombo,
            TextBox nameBox,
            TextBox endpointBox,
            bool keepExistingValues)
        {
            var selected = ResolveBrandAiProviderTemplate(providers, provider);
            var currentModel = GetBrandAiComboValue(modelIdCombo);
            var targetModel = keepExistingValues && !string.IsNullOrWhiteSpace(currentModel)
                ? currentModel
                : selected.ModelId;
            var options = GetBrandAiProviderModelOptions(selected, targetModel);
            modelIdCombo.ItemsSource = options;
            SetBrandAiComboSelection(modelIdCombo, targetModel);

            if (!keepExistingValues || string.IsNullOrWhiteSpace(nameBox.Text))
            {
                nameBox.Text = selected.DisplayName;
            }

            if (!keepExistingValues || string.IsNullOrWhiteSpace(endpointBox.Text))
            {
                endpointBox.Text = selected.Endpoint;
            }
        }

        private static BrandAiProviderTemplate ResolveBrandAiProviderTemplate(List<BrandAiProviderTemplate> providers, string provider)
        {
            if (providers.Count == 0)
            {
                return new BrandAiProviderTemplate("OpenAI", "OpenAI", "gpt-4.1-mini", "https://api.openai.com/v1/chat/completions");
            }

            var value = (provider ?? string.Empty).Trim();
            return providers.FirstOrDefault(item =>
                    string.Equals(item.Provider, value, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(item.DisplayName, value, StringComparison.OrdinalIgnoreCase)
                    || GetBrandAiProviderShortName(item.Provider).IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0
                    || value.IndexOf(GetBrandAiProviderShortName(item.Provider), StringComparison.OrdinalIgnoreCase) >= 0)
                ?? providers[0];
        }

        private static string[] GetBrandAiProviderModelOptions(BrandAiProviderTemplate provider, string selectedModel)
        {
            var options = new List<string>();
            void Add(string value)
            {
                if (!string.IsNullOrWhiteSpace(value)
                    && !options.Any(item => string.Equals(item, value.Trim(), StringComparison.OrdinalIgnoreCase)))
                {
                    options.Add(value.Trim());
                }
            }

            Add(selectedModel);
            Add(provider.ModelId);
            var code = provider.DisplayName;
            if (string.Equals(code, "DeepSeek", StringComparison.OrdinalIgnoreCase))
            {
                Add("deepseek-v4-pro");
                Add("deepseek-v4-flash");
                Add("deepseek-chat");
            }
            else if (string.Equals(code, "Doubao", StringComparison.OrdinalIgnoreCase))
            {
                Add("doubao-seed-1-6");
                Add("doubao-seed-1-6-thinking");
            }
            else if (string.Equals(code, "Kimi", StringComparison.OrdinalIgnoreCase))
            {
                Add("kimi-k2.6");
                Add("kimi-k2-0905-preview");
                Add("moonshot-v1-128k");
            }
            else if (string.Equals(code, "MiniMax", StringComparison.OrdinalIgnoreCase))
            {
                Add("MiniMax-M3");
                Add("MiniMax-Text-01");
                Add("MiniMax-01");
            }
            else if (string.Equals(code, "Tencent", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "Hunyuan", StringComparison.OrdinalIgnoreCase))
            {
                Add("hunyuan-turbos-latest");
                Add("hunyuan-turbo");
                Add("hunyuan-lite");
                Add("hunyuan-pro");
            }
            else if (string.Equals(code, "Qwen", StringComparison.OrdinalIgnoreCase))
            {
                Add("qwen-plus");
                Add("qwen-max");
                Add("qwen-turbo");
            }
            else if (string.Equals(code, "ERNIE", StringComparison.OrdinalIgnoreCase))
            {
                Add("ernie-4.5-turbo-128k");
                Add("ernie-4.0-turbo-128k");
            }
            else if (string.Equals(code, "GLM", StringComparison.OrdinalIgnoreCase))
            {
                Add("glm-4-flash-250414");
                Add("glm-4-flash");
            }
            else if (string.Equals(code, "SiliconFlow", StringComparison.OrdinalIgnoreCase))
            {
                Add("deepseek-ai/DeepSeek-V3");
                Add("Qwen/Qwen2.5-72B-Instruct");
            }
            else if (string.Equals(code, "MoArk", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "模力方舟", StringComparison.OrdinalIgnoreCase)
                || string.Equals(code, "PPIO", StringComparison.OrdinalIgnoreCase))
            {
                Add("deepseek/deepseek-v3/community");
                Add("deepseek/deepseek-r1/community");
                Add("Qwen2.5-72B-Instruct");
            }
            else if (string.Equals(code, "OpenAI", StringComparison.OrdinalIgnoreCase))
            {
                Add("gpt-4.1-mini");
                Add("gpt-4.1");
                Add("gpt-4o-mini");
            }
            else if (string.Equals(code, "Google", StringComparison.OrdinalIgnoreCase))
            {
                Add("gemini-2.0-flash");
                Add("gemini-1.5-pro");
            }
            else if (string.Equals(code, "xAI", StringComparison.OrdinalIgnoreCase))
            {
                Add("grok-3-mini");
                Add("grok-3");
            }

            return options.Count == 0 ? new[] { provider.ModelId } : options.ToArray();
        }

        private static string BuildBrandAiServiceModelDisplayName(BrandAiProviderTemplate provider, string modelId)
        {
            var providerName = GetBrandAiProviderShortName(provider.Provider);
            return string.IsNullOrWhiteSpace(modelId) ? providerName : providerName + "-" + modelId.Trim();
        }

        private static string GetBrandAiComboValue(ComboBox combo)
        {
            return ((combo.SelectedItem as string) ?? combo.Text ?? string.Empty).Trim();
        }

        private static string NormalizeBrandAiEndpointText(string endpoint, bool _ignored, bool fullUrl)
        {
            var text = (endpoint ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            if (!fullUrl)
            {
                return text;
            }

            return OpenAICompatibleTranslationClient.NormalizeEndpointForUi(text, "chat/completions");
        }

        private static void SetBrandAiComboSelection(ComboBox combo, string value)
        {
            var target = (value ?? string.Empty).Trim();
            foreach (var item in combo.ItemsSource?.Cast<object>() ?? combo.Items.Cast<object>())
            {
                var text = item as string;
                if (text != null && string.Equals(text, target, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = text;
                    return;
                }
            }

            combo.SelectedItem = combo.Items.Count > 0 ? combo.Items[0] : null;
        }

        private static bool IsBrandAiCustomModel(CustomAiModelConfig model)
        {
            if (model == null)
            {
                return false;
            }

            if (string.Equals(model.Provider, "自定义模型", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var provider = ResolveBrandAiProviderTemplate(CreateBrandAiProviderTemplates(), model.Provider);
            return !string.Equals(provider.Provider, model.Provider, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(model.Endpoint)
                    && !string.Equals(provider.Endpoint, model.Endpoint, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsBrandAiFullUrlEndpoint(string endpoint)
        {
            var text = (endpoint ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            return text.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
                || text.EndsWith("/v1", StringComparison.OrdinalIgnoreCase)
                || text.EndsWith("/api/v1", StringComparison.OrdinalIgnoreCase)
                || text.EndsWith("/api/v3", StringComparison.OrdinalIgnoreCase)
                || text.EndsWith("/api/paas/v4", StringComparison.OrdinalIgnoreCase)
                || text.EndsWith("/compatible-mode/v1", StringComparison.OrdinalIgnoreCase)
                || text.EndsWith("/openai/v1", StringComparison.OrdinalIgnoreCase);
        }

        private static List<string> GetBrandAiModelMissingFields(string endpoint, string modelId, string apiKey)
        {
            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(endpoint))
            {
                missing.Add("API 地址");
            }

            if (string.IsNullOrWhiteSpace(modelId))
            {
                missing.Add("模型 ID");
            }

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                missing.Add("API Key");
            }

            return missing;
        }

        private UIElement CreateBrandAiModelField(Control input, string hint)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 22) };
            stack.Children.Add(CreateBrandAiInputFrame(input));
            if (!string.IsNullOrWhiteSpace(hint))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = hint,
                    FontSize = 11,
                    Margin = new Thickness(14, 7, 0, 0),
                    Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme))
                });
            }

            return stack;
        }

        private UIElement CreateBrandAiModelApiKeyField(TextBox visibleTextBox, PasswordBox passwordBox, string hint)
        {
            return CreateBrandAiModelApiKeyField(CreateBrandAiFieldLabel("API 密钥", true, null), visibleTextBox, passwordBox, hint);
        }

        private UIElement CreateBrandAiModelApiKeyField(UIElement label, TextBox visibleTextBox, PasswordBox passwordBox, string hint)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 22) };
            stack.Children.Add(label);
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            visibleTextBox.Visibility = Visibility.Collapsed;
            Grid.SetColumn(passwordBox, 0);
            grid.Children.Add(passwordBox);
            Grid.SetColumn(visibleTextBox, 0);
            grid.Children.Add(visibleTextBox);
            var passwordPlaceholder = new TextBlock
            {
                Text = "API 密钥 *",
                FontSize = 14,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false,
                Visibility = string.IsNullOrWhiteSpace(passwordBox.Password) ? Visibility.Visible : Visibility.Collapsed
            };
            Grid.SetColumn(passwordPlaceholder, 0);
            grid.Children.Add(passwordPlaceholder);
            passwordBox.PasswordChanged += (sender, args) =>
            {
                passwordPlaceholder.Visibility = string.IsNullOrWhiteSpace(passwordBox.Password) && passwordBox.Visibility == Visibility.Visible
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            };
            var toggle = new Button
            {
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                Content = CreateBrandMenuIcon(BrandMenuIconKind.View, DockPalette.SecondaryText(_isLightTheme)),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null
            };
            toggle.Template = CreateBrandBackIconButtonTemplate();
            toggle.Click += (sender, args) =>
            {
                if (passwordBox.Visibility == Visibility.Visible)
                {
                    visibleTextBox.Text = passwordBox.Password;
                    passwordBox.Visibility = Visibility.Collapsed;
                    visibleTextBox.Visibility = Visibility.Visible;
                    passwordPlaceholder.Visibility = Visibility.Collapsed;
                }
                else
                {
                    passwordBox.Password = visibleTextBox.Text;
                    visibleTextBox.Visibility = Visibility.Collapsed;
                    passwordBox.Visibility = Visibility.Visible;
                    passwordPlaceholder.Visibility = string.IsNullOrWhiteSpace(passwordBox.Password) ? Visibility.Visible : Visibility.Collapsed;
                }
            };
            Grid.SetColumn(toggle, 1);
            grid.Children.Add(toggle);
            stack.Children.Add(CreateBrandAiInputFrame(grid));
            if (!string.IsNullOrWhiteSpace(hint))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = hint,
                    FontSize = 11,
                    Margin = new Thickness(14, 7, 0, 0),
                    Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme))
                });
            }

            return stack;
        }

        private Border CreateBrandAiInputFrame(UIElement child)
        {
            return new Border
            {
                Height = 28,
                Padding = new Thickness(10, 0, 8, 0),
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Child = child
            };
        }

        private TextBox CreateBrandAiModelTextBox(string text, string placeholder)
        {
            var input = new TextBox
            {
                Text = text ?? string.Empty,
                FontSize = 13,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center,
                CaretBrush = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                FocusVisualStyle = null
            };
            input.Template = CreateLauncherSearchTextBoxTemplate(placeholder, 14);
            return input;
        }

        private ComboBox CreateBrandAiModelComboBox(string[] items, string selected)
        {
            var itemStyle = new Style(typeof(ComboBoxItem));
            itemStyle.Setters.Add(new Setter(Control.ForegroundProperty, new SolidColorBrush(DockPalette.Text(_isLightTheme))));
            itemStyle.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            itemStyle.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            itemStyle.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 0, 10, 0)));
            itemStyle.Setters.Add(new Setter(FrameworkElement.HeightProperty, 28.0));
            itemStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            itemStyle.Setters.Add(new Setter(Control.TemplateProperty, CreateBrandAiComboBoxItemTemplate(_isLightTheme)));

            var box = new ComboBox
            {
                Height = 28,
                MinWidth = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = items,
                SelectedItem = items.FirstOrDefault(item => string.Equals(item, selected, StringComparison.OrdinalIgnoreCase)) ?? items.FirstOrDefault(),
                MaxDropDownHeight = 304,
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(0),
                ItemContainerStyle = itemStyle,
                FocusVisualStyle = null,
                Template = CreateBrandAiComboBoxTemplate()
            };
            return box;
        }

        private ControlTemplate CreateBrandAiComboBoxTemplate()
        {
            var template = new ControlTemplate(typeof(ComboBox));
            var root = new FrameworkElementFactory(typeof(Border));
            root.Name = "BrandAiComboBoxRoot";
            root.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            root.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            root.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            root.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));

            var grid = new FrameworkElementFactory(typeof(Grid));

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 0, 26, 0));
            presenter.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ComboBox.SelectionBoxItemProperty));
            presenter.SetValue(ContentPresenter.ContentTemplateProperty, new TemplateBindingExtension(ComboBox.SelectionBoxItemTemplateProperty));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            presenter.SetValue(UIElement.IsHitTestVisibleProperty, false);
            grid.AppendChild(presenter);

            var toggle = new FrameworkElementFactory(typeof(ToggleButton));
            toggle.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            toggle.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Stretch);
            toggle.SetValue(UIElement.FocusableProperty, false);
            toggle.SetBinding(
                ToggleButton.IsCheckedProperty,
                new System.Windows.Data.Binding("IsDropDownOpen")
                {
                    RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent),
                    Mode = System.Windows.Data.BindingMode.TwoWay
                });
            toggle.SetValue(ButtonBase.ClickModeProperty, ClickMode.Press);
            toggle.SetValue(Control.TemplateProperty, CreateBrandAiComboBoxToggleTemplate());
            grid.AppendChild(toggle);

            var popup = new FrameworkElementFactory(typeof(Popup));
            popup.Name = "PART_Popup";
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetValue(Popup.FocusableProperty, false);
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Bottom);
            popup.SetValue(Popup.VerticalOffsetProperty, 6.0);
            popup.SetValue(Popup.IsOpenProperty, new TemplateBindingExtension(ComboBox.IsDropDownOpenProperty));

            var popupBorder = new FrameworkElementFactory(typeof(Border));
            popupBorder.SetValue(Border.MinWidthProperty, new TemplateBindingExtension(FrameworkElement.ActualWidthProperty));
            popupBorder.SetValue(Border.PaddingProperty, new Thickness(6));
            popupBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            popupBorder.SetValue(Border.BackgroundProperty, new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)));
            popupBorder.SetValue(Border.BorderBrushProperty, new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)));
            popupBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));

            var scroll = new FrameworkElementFactory(typeof(ScrollViewer));
            scroll.SetValue(ScrollViewer.MaxHeightProperty, 220.0);
            scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);

            var itemsPresenter = new FrameworkElementFactory(typeof(ItemsPresenter));
            scroll.AppendChild(itemsPresenter);
            popupBorder.AppendChild(scroll);
            popup.AppendChild(popupBorder);
            grid.AppendChild(popup);

            root.AppendChild(grid);
            template.VisualTree = root;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(DockPalette.BrandTitleSelectorMenuBorder(_isLightTheme)), "BrandAiComboBoxRoot"));
            template.Triggers.Add(hover);

            var focused = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focused.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(DockPalette.BrandTitleSelectorMenuBorder(_isLightTheme)), "BrandAiComboBoxRoot"));
            template.Triggers.Add(focused);

            var opened = new Trigger { Property = ComboBox.IsDropDownOpenProperty, Value = true };
            opened.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(DockPalette.BrandTitleSelectorMenuBorder(_isLightTheme)), "BrandAiComboBoxRoot"));
            template.Triggers.Add(opened);

            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
            template.Triggers.Add(disabled);

            return template;
        }

        private ControlTemplate CreateBrandAiComboBoxToggleTemplate()
        {
            var template = new ControlTemplate(typeof(ToggleButton));
            var grid = new FrameworkElementFactory(typeof(Grid));
            grid.SetValue(Panel.BackgroundProperty, Brushes.Transparent);

            var arrowBorder = new FrameworkElementFactory(typeof(Border));
            arrowBorder.SetValue(FrameworkElement.WidthProperty, 16.0);
            arrowBorder.SetValue(FrameworkElement.HeightProperty, 16.0);
            arrowBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            arrowBorder.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            arrowBorder.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            arrowBorder.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            arrowBorder.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 6, 0));

            var arrowCanvas = new FrameworkElementFactory(typeof(Canvas));
            arrowCanvas.SetValue(FrameworkElement.WidthProperty, 12.0);
            arrowCanvas.SetValue(FrameworkElement.HeightProperty, 12.0);
            arrowCanvas.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            arrowCanvas.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            var arrowPath = new FrameworkElementFactory(typeof(Path));
            arrowPath.SetValue(Path.DataProperty, Geometry.Parse("M3 4.75L6 7.75L9 4.75"));
            arrowPath.SetValue(Path.StrokeProperty, new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)));
            arrowPath.SetValue(Path.StrokeThicknessProperty, 1.3);
            arrowPath.SetValue(Path.StrokeStartLineCapProperty, PenLineCap.Round);
            arrowPath.SetValue(Path.StrokeEndLineCapProperty, PenLineCap.Round);
            arrowPath.SetValue(Path.StrokeLineJoinProperty, PenLineJoin.Round);
            arrowPath.SetValue(Path.FillProperty, Brushes.Transparent);

            arrowCanvas.AppendChild(arrowPath);
            arrowBorder.AppendChild(arrowCanvas);
            grid.AppendChild(arrowBorder);
            template.VisualTree = grid;
            return template;
        }

        private static ControlTemplate CreateBrandAiComboBoxItemTemplate(bool light)
        {
            var template = new ControlTemplate(typeof(ComboBoxItem));
            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "BrandAiComboBoxItemBorder";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            border.AppendChild(presenter);
            template.VisualTree = border;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(DockPalette.BrandSidebarHover(light)), "BrandAiComboBoxItemBorder"));
            template.Triggers.Add(hover);

            var selected = new Trigger { Property = ComboBoxItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(DockPalette.BrandSidebarHover(light)), "BrandAiComboBoxItemBorder"));
            template.Triggers.Add(selected);
            return template;
        }

        private ControlTemplate CreateBrandAiPasswordBoxTemplate(string placeholder)
        {
            var template = new ControlTemplate(typeof(PasswordBox));
            var grid = new FrameworkElementFactory(typeof(Grid));
            var presenter = new FrameworkElementFactory(typeof(ScrollViewer));
            presenter.Name = "PART_ContentHost";
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            grid.AppendChild(presenter);
            template.VisualTree = grid;
            return template;
        }

        private static List<BrandAiProviderTemplate> CreateBrandAiProviderTemplates()
        {
            return new List<BrandAiProviderTemplate>
            {
                new BrandAiProviderTemplate("深度求索（DeepSeek）", "DeepSeek", "deepseek-chat", "https://api.deepseek.com/v1/chat/completions"),
                new BrandAiProviderTemplate("火山引擎（Doubao）", "Doubao", "doubao-seed-1-6", "https://ark.cn-beijing.volces.com/api/v3/chat/completions"),
                new BrandAiProviderTemplate("月之暗面（Kimi）", "Kimi", "kimi-k2.6", "https://api.moonshot.ai/v1/chat/completions"),
                new BrandAiProviderTemplate("MiniMax", "MiniMax", "MiniMax-M3", "https://api.minimaxi.com/v1/chat/completions"),
                new BrandAiProviderTemplate("腾讯云（Hunyuan）", "腾讯云", "hunyuan-turbos-latest", "https://api.hunyuan.cloud.tencent.com/v1/chat/completions"),
                new BrandAiProviderTemplate("模力方舟（MoArk）", "模力方舟", "Qwen2.5-72B-Instruct", "https://api.moark.com/v1/chat/completions"),
                new BrandAiProviderTemplate("PPIO", "PPIO", "deepseek/deepseek-v3/community", "https://api.ppio.com/openai/v1/chat/completions"),
                new BrandAiProviderTemplate("千问（Qwen）", "Qwen", "qwen-plus", "https://dashscope.aliyuncs.com/compatible-mode/v1/chat/completions"),
                new BrandAiProviderTemplate("小米（MiMo）", "MiMo", "mimo", string.Empty),
                new BrandAiProviderTemplate("美团（LongCat）", "LongCat", "longcat", string.Empty),
                new BrandAiProviderTemplate("百度云（ERNIE）", "ERNIE", "ernie-4.5-turbo-128k", "https://qianfan.baidubce.com/v2/chat/completions"),
                new BrandAiProviderTemplate("智普（GLM）", "GLM", "glm-4-flash-250414", "https://open.bigmodel.cn/api/paas/v4/chat/completions"),
                new BrandAiProviderTemplate("硅基流动（SiliconFlow）", "SiliconFlow", "deepseek-ai/DeepSeek-V3", "https://api.siliconflow.cn/v1/chat/completions"),
                new BrandAiProviderTemplate("OpenAI", "OpenAI", "gpt-4.1-mini", "https://api.openai.com/v1/chat/completions"),
                new BrandAiProviderTemplate("Google", "Google", "gemini-2.0-flash", "https://generativelanguage.googleapis.com/v1beta/openai/chat/completions"),
                new BrandAiProviderTemplate("xAI", "xAI", "grok-3-mini", "https://api.x.ai/v1/chat/completions")
            };
        }

        private UIElement CreateBrandAccountCard()
        {
            var border = new Border
            {
                Height = 150,
                Margin = new Thickness(0, 0, 0, 14),
                Padding = new Thickness(20),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme))
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var avatar = new Border
            {
                Width = 48,
                Height = 48,
                CornerRadius = new CornerRadius(24),
                Background = new SolidColorBrush(DockPalette.ActiveIcon),
                Child = new TextBlock { Text = GetBrandAvatarText(), Foreground = Brushes.White, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            Grid.SetColumn(avatar, 0);
            grid.Children.Add(avatar);
            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
            info.Children.Add(new TextBlock { Text = "墨鱼 AI 账号", FontSize = 18, Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)), FontWeight = FontWeights.SemiBold });
            info.Children.Add(new TextBlock { Text = "登录并激活后，全部工具才会放行；账号状态保存在本机加密文件中。", FontSize = 12, Margin = new Thickness(0, 8, 0, 0), Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)), TextWrapping = TextWrapping.Wrap });
            var openAccount = CreateBrandMiniActionButton("打开账号面板", OpenAccountPanel);
            openAccount.Margin = new Thickness(0, 12, 0, 0);
            openAccount.HorizontalAlignment = HorizontalAlignment.Left;
            info.Children.Add(openAccount);
            Grid.SetColumn(info, 1);
            grid.Children.Add(info);
            border.Child = grid;
            return border;
        }

        private UIElement CreateBrandAccountList()
        {
            var border = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                Padding = new Thickness(16, 10, 16, 10)
            };
            var stack = new StackPanel();
            stack.Children.Add(CreateBrandAccountRow("账号与授权", "打开", OpenAccountPanel));
            stack.Children.Add(CreateBrandAccountRow("设备管理", "打开", OpenAccountPanel));
            stack.Children.Add(CreateBrandAccountRow("AI 能量", "即将开放"));
            stack.Children.Add(CreateBrandAccountRow("代金券", "即将开放"));
            stack.Children.Add(CreateBrandAccountRow("支付记录", "即将开放"));
            stack.Children.Add(CreateBrandAccountRow("退出账号", "打开", OpenAccountPanel));
            border.Child = stack;
            return border;
        }

        private UIElement CreateBrandAccountRow(string title, string value)
        {
            return CreateBrandAccountRow(title, value, null);
        }

        private UIElement CreateBrandAccountRow(string title, string value, Action? action)
        {
            var grid = new Grid { Height = 44 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(new TextBlock { Text = title, FontSize = 13, Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)), VerticalAlignment = VerticalAlignment.Center });
            if (action != null)
            {
                var button = CreateBrandMiniActionButton(value, action);
                button.Height = 26;
                button.MinWidth = 0;
                button.Padding = new Thickness(8, 0, 8, 0);
                button.FontSize = 12;
                button.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(button, 1);
                grid.Children.Add(button);
            }
            else
            {
                var right = new TextBlock { Text = string.IsNullOrWhiteSpace(value) ? "›" : value + "  ›", FontSize = 13, Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(right, 1);
                grid.Children.Add(right);
            }
            return grid;
        }

        private static string GetBrandPersonalPageTitle(BrandPersonalPage page)
        {
            switch (page)
            {
                case BrandPersonalPage.Data:
                    return "我的数据";
                case BrandPersonalPage.Team:
                    return "团队空间";
                case BrandPersonalPage.Settings:
                    return "设置";
                case BrandPersonalPage.Agent:
                    return "AI Agent";
                case BrandPersonalPage.Model:
                    return "AI 模型";
                default:
                    return "我的账号";
            }
        }

        private UIElement CreateBrandPanelHeader(string title)
        {
            var grid = new Grid
            {
                Margin = new Thickness(0, 0, 0, 18),
                MinHeight = 72,
                Background = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            _brandPanelHeader = grid;
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(9) });

            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleElement = IsBrandDetailOnlyMode()
                ? CreateBrandPanelTitleSelector(title)
                : CreateBrandPanelPlainTitle(title);
            Grid.SetColumn(titleElement, 0);
            Grid.SetColumnSpan(titleElement, 2);
            Grid.SetRow(titleElement, 1);
            grid.Children.Add(titleElement);

            var line = new Border
            {
                Height = 1,
                Background = new SolidColorBrush(DockPalette.BrandTitleSelectorLine(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Bottom
            };
            Grid.SetColumnSpan(line, 2);
            Grid.SetRow(line, 2);
            grid.Children.Add(line);

            return grid;
        }

        private UIElement CreateBrandPanelWindowControls()
        {
            var controls = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0)
            };

            _brandPanelPinButton = CreateBrandPanelTitleButton("置顶", BrandMenuIconKind.Pin);
            _brandPanelPinButton.Click += (sender, args) => ToggleBrandPanelTopmost();
            controls.Children.Add(_brandPanelPinButton);

            _brandPanelCollapseButton = CreateBrandPanelTitleButton("收起", BrandMenuIconKind.Collapse);
            _brandPanelCollapseButton.Click += (sender, args) => ToggleBrandSidebarCollapsed();
            controls.Children.Add(_brandPanelCollapseButton);

            var closeIcon = CreateBrandPanelCloseIcon();
            closeIcon.IsHitTestVisible = false;
            var close = new Button
            {
                Width = 48,
                Height = 28,
                Margin = new Thickness(0),
                Content = closeIcon,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.Arrow,
                VerticalAlignment = VerticalAlignment.Top
            };
            close.Template = CreateBrandPanelCaptionButtonTemplate(true);
            ApplyBrandPanelCloseButtonState(close, false, false, _isLightTheme);
            close.MouseEnter += (sender, args) => ApplyBrandPanelCloseButtonState(close, true, false, _isLightTheme);
            close.MouseMove += (sender, args) => ApplyBrandPanelCloseButtonState(close, true, IsInsideBrandPanelCaptionColorBlock(close, args.GetPosition(close)), _isLightTheme);
            close.MouseLeave += (sender, args) => ApplyBrandPanelCloseButtonState(close, false, false, _isLightTheme);
            close.PreviewMouseLeftButtonDown += (sender, args) => ApplyBrandPanelCloseButtonState(close, true, IsInsideBrandPanelCaptionColorBlock(close, args.GetPosition(close)), _isLightTheme);
            close.PreviewMouseLeftButtonUp += (sender, args) => ApplyBrandPanelCloseButtonState(close, close.IsMouseOver, close.IsMouseOver && IsInsideBrandPanelCaptionColorBlock(close, args.GetPosition(close)), _isLightTheme);
            close.Click += (sender, args) =>
            {
                CloseBrandPanelSectionPopup();
                StopBrandHeroAutoTimer();
                _brandPanelWindow?.Hide();
            };
            _brandPanelCloseButton = close;
            controls.Children.Add(close);
            RefreshBrandPanelTitleButtons();
            return controls;
        }

        private UIElement CreateBrandPanelPlainTitle(string title)
        {
            return new TextBlock
            {
                Text = title,
                Tag = "brand-primary",
                FontSize = 16,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
        }

        private UIElement CreateBrandPanelTitleSelector(string title)
        {
            var root = new Grid
            {
                Height = 36,
                Width = 132,
                MinWidth = 132,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            _brandPanelTitleSelectorRoot = root;

            var button = new Button
            {
                Padding = new Thickness(0),
                Width = 132,
                MinWidth = 132,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Stretch,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            button.Template = CreateTransparentButtonTemplate();

            var content = new Grid
            {
                Width = 132,
                Height = 24,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            var titleBlock = new TextBlock
            {
                Text = title,
                Tag = "brand-primary",
                FontSize = 16,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center,
                Height = 24,
                LineHeight = 24,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(titleBlock, 0);
            content.Children.Add(titleBlock);
            var arrow = CreateBrandPanelDropdownArrow(DockPalette.Text(_isLightTheme));
            arrow.Margin = new Thickness(8, 0, 0, 0);
            arrow.HorizontalAlignment = HorizontalAlignment.Left;
            arrow.VerticalAlignment = VerticalAlignment.Center;
            arrow.RenderTransform = new TranslateTransform(0, -6);
            Grid.SetColumn(arrow, 1);
            content.Children.Add(arrow);
            button.Content = content;

            root.Children.Add(button);

            button.Click += (sender, args) => OpenBrandPanelSectionDropdown(root);
            button.MouseEnter += (sender, args) => OpenBrandPanelSectionDropdown(root);
            root.MouseEnter += (sender, args) => OpenBrandPanelSectionDropdown(root);
            root.PreviewMouseLeftButtonDown += (sender, args) =>
            {
                OpenBrandPanelSectionDropdown(root);
                args.Handled = true;
            };
            root.MouseLeave += (sender, args) => ScheduleCloseBrandPanelSectionPopup(root);
            return root;
        }

        private static FrameworkElement CreateBrandPanelDropdownArrow(Color color)
        {
            return new Viewbox
            {
                Width = 20,
                Height = 20,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new Path
                {
                    Data = Geometry.Parse("M17 20L24 14L31 20 M17 28L24 34L31 28"),
                    Stroke = new SolidColorBrush(color),
                    StrokeThickness = 1.1,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    StrokeLineJoin = PenLineJoin.Round,
                    Fill = Brushes.Transparent
                }
            };
        }

        private Button CreateBrandPanelTitleButton(string tooltip, BrandMenuIconKind iconKind)
        {
            var button = new Button
            {
                Width = 48,
                Height = 28,
                Margin = new Thickness(0),
                Padding = new Thickness(0),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.Arrow,
                ToolTip = tooltip,
                Tag = iconKind,
                VerticalAlignment = VerticalAlignment.Top
            };
            button.Template = CreateBrandPanelCaptionButtonTemplate(false);
            button.Content = CreateBrandCaptionMenuIcon(iconKind, DockPalette.SecondaryText(_isLightTheme), false);
            ApplyBrandPanelCaptionButtonState(button, false, false);
            button.MouseEnter += (sender, args) => ApplyBrandPanelCaptionButtonState(button, true, false);
            button.MouseMove += (sender, args) => ApplyBrandPanelCaptionButtonState(button, true, IsInsideBrandPanelCaptionColorBlock(button, args.GetPosition(button)));
            button.MouseLeave += (sender, args) => ApplyBrandPanelCaptionButtonState(button, false, false);
            button.PreviewMouseLeftButtonDown += (sender, args) => ApplyBrandPanelCaptionButtonState(button, true, IsInsideBrandPanelCaptionColorBlock(button, args.GetPosition(button)));
            button.PreviewMouseLeftButtonUp += (sender, args) => ApplyBrandPanelCaptionButtonState(button, button.IsMouseOver, button.IsMouseOver && IsInsideBrandPanelCaptionColorBlock(button, args.GetPosition(button)));
            return button;
        }

        private void ToggleBrandPanelTopmost()
        {
            if (_brandPanelWindow == null)
            {
                return;
            }

            _brandPanelWindow.Topmost = !_brandPanelWindow.Topmost;
            RefreshBrandPanelTitleButtons();
            if (_brandPanelWindow.Topmost)
            {
                _brandPanelWindow.Activate();
            }
        }

        private Window CreateBrandPanelSectionDropdownWindow(FrameworkElement target)
        {
            var window = new Window
            {
                Title = "墨鱼 for CDR 分区切换",
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                Topmost = false,
                ShowActivated = false,
                Opacity = 0,
                SizeToContent = SizeToContent.WidthAndHeight
            };
            window.Content = CreateBrandPanelSectionDropdownContent(target);
            window.MouseEnter += (sender, args) => _brandPanelSectionPopupCloseTimer?.Stop();
            window.MouseLeave += (sender, args) => ScheduleCloseBrandPanelSectionPopup(target);
            window.PreviewMouseLeftButtonDown += (sender, args) => TrySelectBrandPanelSectionFromDropdownPoint(args.GetPosition(window), args);
            try
            {
                if (_brandPanelWindow != null)
                {
                    var ownerHandle = new WindowInteropHelper(_brandPanelWindow).Handle;
                    if (ownerHandle != IntPtr.Zero)
                    {
                        new WindowInteropHelper(window).Owner = ownerHandle;
                    }
                }
            }
            catch
            {
            }

            return window;
        }

        private FrameworkElement CreateBrandPanelSectionDropdownContent(FrameworkElement target)
        {
            var frame = new Border
            {
                MinWidth = 136,
                Padding = new Thickness(4),
                Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 18,
                    ShadowDepth = 6,
                    Opacity = 0.18,
                    Color = Colors.Black
                }
            };

            var sections = GetBrandPanelSections();
            var stack = new StackPanel();
            foreach (var section in sections)
            {
                stack.Children.Add(CreateBrandPanelSectionPopupItem(section));
            }

            frame.Child = stack;
            frame.MouseEnter += (sender, args) => _brandPanelSectionPopupCloseTimer?.Stop();
            frame.MouseLeave += (sender, args) => ScheduleCloseBrandPanelSectionPopup(target);
            frame.PreviewMouseLeftButtonDown += (sender, args) => TrySelectBrandPanelSectionFromDropdownPoint(args.GetPosition(frame), args);
            stack.PreviewMouseLeftButtonDown += (sender, args) => TrySelectBrandPanelSectionFromDropdownPoint(args.GetPosition(stack), args);
            return frame;
        }

        private static BrandPanelSection[] GetBrandPanelSections()
        {
            return new[]
            {
                BrandPanelSection.UserCenter,
                BrandPanelSection.Market,
                BrandPanelSection.Assets,
                BrandPanelSection.Settings,
                BrandPanelSection.About
            };
        }

        private void TrySelectBrandPanelSectionFromDropdownPoint(Point point, MouseButtonEventArgs args)
        {
            var sections = GetBrandPanelSections();
            var index = (int)Math.Floor(Math.Max(0, point.Y - 4) / 30);
            if (index < 0 || index >= sections.Length)
            {
                return;
            }

            SelectBrandPanelSectionFromPopup(sections[index]);
            args.Handled = true;
        }

        private FrameworkElement CreateBrandPanelSectionPopupItem(BrandPanelSection section)
        {
            var active = section == _brandActiveSection;
            var item = new Border
            {
                Height = 30,
                MinWidth = 128,
                Padding = new Thickness(0),
                Background = active ? new SolidColorBrush(DockPalette.ActiveBackground(_isLightTheme)) : Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(4),
                Cursor = System.Windows.Input.Cursors.Arrow,
                Child = new Border
                {
                    Padding = new Thickness(18, 0, 12, 0),
                    Child = new TextBlock
                    {
                        Text = GetBrandPanelTitle(section),
                        FontSize = 13,
                        Foreground = new SolidColorBrush(active
                            ? DockPalette.Text(_isLightTheme)
                            : DockPalette.SecondaryText(_isLightTheme)),
                        VerticalAlignment = VerticalAlignment.Center
                    }
                }
            };
            item.MouseEnter += (sender, args) =>
            {
                if (section != _brandActiveSection)
                {
                    item.Background = new SolidColorBrush(DockPalette.BrandSidebarHover(_isLightTheme));
                }
            };
            item.MouseLeave += (sender, args) =>
            {
                item.Background = section == _brandActiveSection
                    ? new SolidColorBrush(DockPalette.ActiveBackground(_isLightTheme))
                    : Brushes.Transparent;
            };
            item.MouseLeftButtonDown += (sender, args) =>
            {
                SelectBrandPanelSectionFromPopup(section);
                args.Handled = true;
            };
            item.PreviewMouseLeftButtonDown += (sender, args) =>
            {
                SelectBrandPanelSectionFromPopup(section);
                args.Handled = true;
            };
            return item;
        }

        private void OpenBrandPanelSectionDropdown(FrameworkElement target)
        {
            _brandPanelSectionPopupCloseTimer?.Stop();
            if (_brandPanelSectionDropdownWindow == null)
            {
                _brandPanelSectionDropdownWindow = CreateBrandPanelSectionDropdownWindow(target);
            }
            else
            {
                _brandPanelSectionDropdownWindow.Content = CreateBrandPanelSectionDropdownContent(target);
            }

            PositionBrandPanelSectionDropdown(_brandPanelSectionDropdownWindow, target);
            if (!_brandPanelSectionDropdownWindow.IsVisible)
            {
                _brandPanelSectionDropdownWindow.Show();
                AnimateBrandPanelSectionDropdownOpen(_brandPanelSectionDropdownWindow);
            }
            else
            {
                AnimateBrandPanelSectionDropdownOpen(_brandPanelSectionDropdownWindow);
            }
        }

        private void ScheduleCloseBrandPanelSectionPopup(FrameworkElement titleTarget)
        {
            if (_brandPanelSectionDropdownWindow == null)
            {
                return;
            }

            if (_brandPanelSectionPopupCloseTimer == null)
            {
                _brandPanelSectionPopupCloseTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(140)
                };
                _brandPanelSectionPopupCloseTimer.Tick += (sender, args) =>
                {
                    _brandPanelSectionPopupCloseTimer?.Stop();
                    if (_brandPanelSectionDropdownWindow == null)
                    {
                        return;
                    }

                    if (titleTarget.IsMouseOver || _brandPanelSectionDropdownWindow.IsMouseOver || IsMouseOverBrandPanelSectionPopup())
                    {
                        return;
                    }

                    AnimateBrandPanelSectionDropdownClose(_brandPanelSectionDropdownWindow);
                };
            }

            _brandPanelSectionPopupCloseTimer.Stop();
            _brandPanelSectionPopupCloseTimer.Start();
        }

        private void CloseBrandPanelSectionPopup()
        {
            _brandPanelSectionPopupCloseTimer?.Stop();
            if (_brandPanelSectionDropdownWindow != null)
            {
                AnimateBrandPanelSectionDropdownClose(_brandPanelSectionDropdownWindow);
            }
        }

        private void OnBrandPanelPreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_brandPanelSectionDropdownWindow?.IsVisible != true)
            {
                return;
            }

            if (_brandPanelTitleSelectorRoot?.IsMouseOver == true || _brandPanelSectionDropdownWindow.IsMouseOver || IsMouseOverBrandPanelSectionPopup())
            {
                return;
            }

            CloseBrandPanelSectionPopup();
        }

        private bool IsMouseOverBrandPanelSectionPopup()
        {
            if (_brandPanelSectionDropdownWindow?.IsVisible != true || !TryGetCursorPosition(out var cursor))
            {
                return false;
            }

            try
            {
                var topLeft = _brandPanelSectionDropdownWindow.PointToScreen(new Point(0, 0));
                var bottomRight = _brandPanelSectionDropdownWindow.PointToScreen(new Point(
                    _brandPanelSectionDropdownWindow.ActualWidth,
                    _brandPanelSectionDropdownWindow.ActualHeight));
                var left = Math.Min(topLeft.X, bottomRight.X);
                var right = Math.Max(topLeft.X, bottomRight.X);
                var top = Math.Min(topLeft.Y, bottomRight.Y);
                var bottom = Math.Max(topLeft.Y, bottomRight.Y);
                return cursor.X >= left && cursor.X <= right && cursor.Y >= top && cursor.Y <= bottom;
            }
            catch
            {
                return false;
            }
        }

        private static void PositionBrandPanelSectionDropdown(Window window, FrameworkElement target)
        {
            try
            {
                var screenPoint = target.PointToScreen(new Point(0, target.ActualHeight + 4));
                var source = PresentationSource.FromVisual(target);
                var transform = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
                var dipPoint = transform.Transform(screenPoint);
                window.Left = dipPoint.X;
                window.Top = dipPoint.Y;
            }
            catch
            {
            }
        }

        private bool IsInsideBrandPanelTitleSelector(DependencyObject? source)
        {
            while (source != null)
            {
                if (ReferenceEquals(source, _brandPanelTitleSelectorRoot))
                {
                    return true;
                }

                source = VisualTreeHelper.GetParent(source);
            }

            return false;
        }

        private void TryDragBrandPanelFromTopArea(Window? window, MouseButtonEventArgs args)
        {
            if (args.Handled
                || args.ButtonState != MouseButtonState.Pressed
                || window == null
                || IsInsideBrandPanelTitleSelector(args.OriginalSource as DependencyObject)
                || IsInsideInteractiveElement(args.OriginalSource as DependencyObject))
            {
                return;
            }

            args.Handled = true;
            TryDragWindow(window);
        }

        private static void AnimateBrandPanelSectionDropdownOpen(Window window)
        {
            if (window.Content is FrameworkElement content)
            {
                var transform = content.RenderTransform as TranslateTransform;
                if (transform == null)
                {
                    transform = new TranslateTransform(0, -6);
                    content.RenderTransform = transform;
                }

                content.RenderTransformOrigin = new Point(0.5, 0);
                transform.BeginAnimation(TranslateTransform.YProperty, null);
                transform.Y = -6;
                transform.BeginAnimation(
                    TranslateTransform.YProperty,
                    new DoubleAnimation(0, TimeSpan.FromMilliseconds(150))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
            }

            window.BeginAnimation(UIElement.OpacityProperty, null);
            window.Opacity = 0;
            window.BeginAnimation(
                UIElement.OpacityProperty,
                new DoubleAnimation(1, TimeSpan.FromMilliseconds(130))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
        }

        private static void AnimateBrandPanelSectionDropdownClose(Window window)
        {
            if (!window.IsVisible)
            {
                return;
            }

            var opacity = new DoubleAnimation(0, TimeSpan.FromMilliseconds(110))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            opacity.Completed += (sender, args) =>
            {
                window.BeginAnimation(UIElement.OpacityProperty, null);
                window.Opacity = 0;
                if (window.IsVisible)
                {
                    window.Hide();
                }
            };
            window.BeginAnimation(UIElement.OpacityProperty, opacity);

            if (window.Content is FrameworkElement content)
            {
                var transform = content.RenderTransform as TranslateTransform;
                if (transform == null)
                {
                    transform = new TranslateTransform();
                    content.RenderTransform = transform;
                }

                transform.BeginAnimation(
                    TranslateTransform.YProperty,
                    new DoubleAnimation(-4, TimeSpan.FromMilliseconds(110))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                    });
            }
        }

        private void ToggleBrandSidebarCollapsed()
        {
            _brandPanelLayoutMode = _brandPanelLayoutMode == BrandPanelLayoutMode.DetailOnly
                ? BrandPanelLayoutMode.Full
                : BrandPanelLayoutMode.DetailOnly;

            _brandSidebarCollapsed = !IsBrandNavigationVisible();
            ApplyBrandPanelLayoutMode(true);
            RefreshBrandPanelContent();
            _logger.Info("Addon split floating main panel layout changed: " + _brandPanelLayoutMode);
        }

        private void ApplyBrandSidebarCollapsedState()
        {
            ApplyBrandPanelLayoutMode(false);
        }

        private void ApplyBrandPanelLayoutMode(bool updateWindowWidth)
        {
            if (_brandPanelHeader != null)
            {
                _brandPanelHeader.Margin = new Thickness(0, 0, 0, 18);
            }

            if (_brandContentFrame != null)
            {
                _brandContentFrame.Padding = new Thickness(0);
            }

            if (_brandContentInsetFrame != null)
            {
                _brandContentInsetFrame.Padding = new Thickness(24, 18, 24, 22);
            }

            if (_brandSidebarFrame != null)
            {
                _brandSidebarFrame.Visibility = IsBrandNavigationVisible() ? Visibility.Visible : Visibility.Collapsed;
            }

            if (_brandSidebarColumn != null)
            {
                _brandSidebarColumn.Width = IsBrandNavigationVisible()
                    ? new GridLength(GetBrandSidebarWidth())
                    : new GridLength(0);
            }

            if (_brandMiddleColumn != null)
            {
                _brandMiddleColumn.Width = IsBrandMiddlePaneVisible()
                    ? new GridLength(BrandMiddleColumnWidth)
                    : new GridLength(0);
            }

            _brandSidebarCollapsed = !IsBrandNavigationVisible();
            if (updateWindowWidth && _brandPanelWindow != null)
            {
                _brandPanelWindow.Width = GetBrandPanelWindowWidth();
                _brandPanelWindow.MinWidth = BrandMainPanelDetailWidth;
                MoveFloatingWindow(_brandPanelWindow, _brandPanelWindow.Left, _brandPanelWindow.Top, 80, _dockWindow);
            }

            RefreshBrandMiddleButtons();

            RefreshBrandPanelTitleButtons();
        }

        private void RefreshBrandPanelTitleButtons()
        {
            if (_brandPanelPinButton != null)
            {
                _brandPanelPinButton.ToolTip = _brandPanelWindow?.Topmost == true ? "取消置顶" : "置顶";
                _brandPanelPinButton.Tag = BrandMenuIconKind.Pin;
                ApplyBrandPanelCaptionButtonState(_brandPanelPinButton, _brandPanelPinButton.IsMouseOver, false);
            }

            if (_brandPanelCollapseButton != null)
            {
                _brandPanelCollapseButton.ToolTip = _brandPanelLayoutMode == BrandPanelLayoutMode.DetailOnly ? "展开主面板" : "收起主面板";
                _brandPanelCollapseButton.Tag = _brandPanelLayoutMode == BrandPanelLayoutMode.DetailOnly ? BrandMenuIconKind.Expand : BrandMenuIconKind.Collapse;
                ApplyBrandPanelCaptionButtonState(_brandPanelCollapseButton, _brandPanelCollapseButton.IsMouseOver, false);
            }
        }

        private void ApplyBrandPanelCaptionButtonState(Button button, bool highlightIcon, bool showBlock)
        {
            button.Background = showBlock
                ? new SolidColorBrush(DockPalette.CaptionButtonHover)
                : Brushes.Transparent;
            RefreshBrandPanelTitleButton(button, highlightIcon);
        }

        private void RefreshBrandPanelTitleButton(Button button, bool hovering)
        {
            var iconKind = button.Tag is BrandMenuIconKind kind ? kind : BrandMenuIconKind.Info;
            var active = button == _brandPanelPinButton && _brandPanelWindow?.Topmost == true;
            var color = active
                ? DockPalette.ActiveIcon
                : hovering
                    ? Colors.White
                    : DockPalette.SecondaryText(_isLightTheme);
            button.Content = CreateBrandCaptionMenuIcon(iconKind, color, active);
        }

        private static bool IsInsideBrandPanelCaptionColorBlock(FrameworkElement element, Point point)
        {
            return point.X >= BrandCaptionButtonBlockInset
                && point.X <= element.ActualWidth - BrandCaptionButtonBlockInset
                && point.Y >= 0
                && point.Y <= element.ActualHeight;
        }

        private static bool IsInsideInteractiveElement(DependencyObject? source)
        {
            while (source != null)
            {
                if (source is ButtonBase
                    || source is TextBoxBase
                    || source is Selector
                    || source is ScrollBar
                    || source is ScrollViewer
                    || source is PasswordBox
                    || source is Slider)
                {
                    return true;
                }

                source = VisualTreeHelper.GetParent(source);
            }

            return false;
        }

        private static void TryDragWindow(Window window)
        {
            try
            {
                window.DragMove();
            }
            catch (InvalidOperationException)
            {
            }
        }

        private static void ApplyBrandPanelCloseButtonState(Button button, bool highlightIcon, bool showBlock, bool light)
        {
            if (showBlock)
            {
                button.Background = new SolidColorBrush(DockPalette.WindowsCloseHover);
                button.Foreground = Brushes.White;
                return;
            }

            button.Background = Brushes.Transparent;
            button.Foreground = highlightIcon
                ? Brushes.White
                : new SolidColorBrush(DockPalette.SecondaryText(light));
        }

        private static UIElement CreateBrandPanelCloseIcon()
        {
            var icon = new Path
            {
                Width = 9,
                Height = 9,
                Stretch = Stretch.Uniform,
                StrokeThickness = 0.85,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Data = Geometry.Parse("M2.75,2.75 L10.25,10.25 M10.25,2.75 L2.75,10.25")
            };
            icon.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground")
            {
                RelativeSource = new System.Windows.Data.RelativeSource(
                    System.Windows.Data.RelativeSourceMode.FindAncestor,
                    typeof(Button),
                    1)
            });
            return icon;
        }

        private UIElement CreateBrandSummaryGrid()
        {
            var grid = new Grid
            {
                Margin = new Thickness(4, 2, 4, 0)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.Children.Add(CreateBrandSummaryTile("账号状态", "已登录", 0));
            grid.Children.Add(CreateBrandSummaryTile("会员等级", "Wei Pro", 2));
            return grid;
        }

        private UIElement CreateBrandSummaryTile(string label, string value, int column)
        {
            var border = new Border
            {
                MinHeight = 58,
                Padding = new Thickness(10, 8, 10, 8),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1)
            };
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = label,
                Tag = "brand-tertiary",
                FontSize = 11,
                Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme))
            });
            stack.Children.Add(new TextBlock
            {
                Text = value,
                Tag = "brand-primary",
                FontSize = 13,
                Margin = new Thickness(0, 6, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
            });
            border.Child = stack;
            Grid.SetColumn(border, column);
            return border;
        }

        private UIElement CreateBrandNoticePanel(string title, string description)
        {
            var border = new Border
            {
                MinHeight = 172,
                Margin = new Thickness(4, 2, 4, 0),
                Padding = new Thickness(16),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1)
            };
            var stack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(new TextBlock
            {
                Text = title,
                Tag = "brand-primary",
                FontSize = 14,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                TextAlignment = TextAlignment.Center
            });
            stack.Children.Add(new TextBlock
            {
                Text = description,
                Tag = "brand-secondary",
                FontSize = 12,
                Margin = new Thickness(0, 8, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center
            });
            border.Child = stack;
            return border;
        }

        private static BrandMenuIconKind GetBrandPanelIcon(BrandPanelSection section)
        {
            switch (section)
            {
                case BrandPanelSection.UserCenter:
                    return BrandMenuIconKind.User;
                case BrandPanelSection.Market:
                    return BrandMenuIconKind.Market;
                case BrandPanelSection.Assets:
                    return BrandMenuIconKind.Asset;
                case BrandPanelSection.Settings:
                    return BrandMenuIconKind.Settings;
                case BrandPanelSection.About:
                    return BrandMenuIconKind.Info;
                case BrandPanelSection.Feedback:
                    return BrandMenuIconKind.Help;
                default:
                    return BrandMenuIconKind.Toolbar;
            }
        }

        private static string GetBrandPanelTitle(BrandPanelSection section)
        {
            switch (section)
            {
                case BrandPanelSection.UserCenter:
                    return "用户中心";
                case BrandPanelSection.Market:
                    return "功能市场";
                case BrandPanelSection.Assets:
                    return "我的资产";
                case BrandPanelSection.Settings:
                    return "设置";
                case BrandPanelSection.About:
                    return "关于";
                case BrandPanelSection.Feedback:
                    return "帮助与反馈";
                default:
                    return "用户中心";
            }
        }

        private static string GetBrandPanelSubtitle(BrandPanelSection section)
        {
            switch (section)
            {
                case BrandPanelSection.UserCenter:
                    return "账号信息与同步状态";
                case BrandPanelSection.Market:
                    return "发现和管理扩展能力";
                case BrandPanelSection.Assets:
                    return "素材、插件和云端资产";
                case BrandPanelSection.Settings:
                    return "工具栏外观与快捷操作";
                case BrandPanelSection.About:
                    return "版本、产品与版权信息";
                case BrandPanelSection.Feedback:
                    return "帮助入口与问题反馈";
                default:
                    return string.Empty;
            }
        }

        private UIElement CreateBrandUserInfo()
        {
            var grid = new Grid
            {
                Margin = new Thickness(4, 2, 4, 8)
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var avatar = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(20),
                Background = new SolidColorBrush(DockPalette.ActiveIcon),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = GetBrandAvatarText(),
                    Foreground = Brushes.White,
                    FontSize = 15,
                    FontWeight = FontWeights.Normal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(avatar, 0);
            grid.Children.Add(avatar);

            var textStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            textStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(System.Environment.UserName) ? "Moyu.Cdr 用户" : System.Environment.UserName,
                Tag = "brand-primary",
                FontSize = 14,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            var status = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 4, 0, 0)
            };
            status.Children.Add(new TextBlock
            {
                Text = "Wei Pro",
                FontSize = 12,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(DockPalette.ActiveIcon),
                VerticalAlignment = VerticalAlignment.Center
            });
            status.Children.Add(new TextBlock
            {
                Text = " · 已登录",
                Tag = "brand-secondary",
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            });
            textStack.Children.Add(status);
            Grid.SetColumn(textStack, 1);
            grid.Children.Add(textStack);

            var syncButton = new Button
            {
                Height = 24,
                MinWidth = 58,
                Padding = new Thickness(9, 0, 9, 0),
                Margin = new Thickness(8, 0, 0, 0),
                Content = "云同步",
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.ActiveIcon),
                Background = new SolidColorBrush(DockPalette.ActiveBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.InfoBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            syncButton.Template = CreatePillButtonTemplate(12);
            syncButton.Click += (sender, args) =>
            {
                CloseBrandPopup();
                _logger.Info("Addon split floating dock cloud sync clicked; cloud sync service is not enabled.");
            };
            Grid.SetColumn(syncButton, 2);
            grid.Children.Add(syncButton);
            return grid;
        }

        private UIElement CreateBrandMenuItem(string text, BrandMenuIconKind iconKind, Action? action, bool danger = false)
        {
            var button = new Button
            {
                Height = 36,
                Padding = new Thickness(8, 0, 6, 0),
                Margin = new Thickness(0, 1, 0, 1),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var iconColor = danger ? DockPalette.Danger : DockPalette.MenuIcon(_isLightTheme);
            var icon = CreateBrandMenuIcon(iconKind, iconColor);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var label = new TextBlock
            {
                Text = text,
                Tag = danger ? "brand-danger" : "brand-primary",
                FontSize = 13,
                Foreground = new SolidColorBrush(danger ? DockPalette.Danger : DockPalette.Text(_isLightTheme)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);

            UIElement right = danger
                ? new TextBlock { Text = string.Empty, Width = 8 }
                : CreateBrandChevron();
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);
            button.Content = grid;
            button.Template = CreateBrandMenuButtonTemplate();
            button.Click += (sender, args) =>
            {
                CloseBrandPopup();
                action?.Invoke();
            };
            return button;
        }

        private UIElement CreateBrandSwitchRow(
            string label,
            bool initialOn,
            Action action,
            out TextBlock stateText,
            out Border switchFrame,
            out Border thumb)
        {
            var button = new Button
            {
                Height = 34,
                Padding = new Thickness(10, 0, 8, 0),
                Margin = new Thickness(0, 1, 0, 1),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            button.Template = CreateBrandMenuButtonTemplate();

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = CreateBrandMenuIcon(label.IndexOf("外观", StringComparison.Ordinal) >= 0 ? BrandMenuIconKind.Moon : BrandMenuIconKind.Toolbar, DockPalette.MenuIcon(_isLightTheme));
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);
            var textBlock = new TextBlock
            {
                Text = label,
                Tag = "brand-primary",
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
            };
            Grid.SetColumn(textBlock, 1);
            grid.Children.Add(textBlock);

            switchFrame = new Border
            {
                Width = 46,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(3)
            };
            var switchGrid = new Grid();
            var state = new TextBlock
            {
                Text = initialOn ? "☾" : "☀",
                Tag = "brand-switch-glyph",
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = initialOn ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                Margin = initialOn ? new Thickness(6, 0, 0, 0) : new Thickness(0, 0, 6, 0)
            };
            var knob = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                HorizontalAlignment = initialOn ? HorizontalAlignment.Right : HorizontalAlignment.Left
            };
            switchGrid.Children.Add(state);
            switchGrid.Children.Add(knob);
            switchFrame.Child = switchGrid;
            Grid.SetColumn(switchFrame, 2);
            grid.Children.Add(switchFrame);
            button.Content = grid;
            button.Click += (sender, args) => action();
            stateText = state;
            thumb = knob;
            button.Tag = switchFrame;
            return button;
        }

        private UIElement CreateToolbarQuickSection()
        {
            var root = new Grid
            {
                Margin = new Thickness(4, 1, 4, 0)
            };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var title = new TextBlock
            {
                Text = "工具栏快捷功能",
                Tag = "brand-tertiary",
                FontSize = 11,
                Margin = new Thickness(2, 0, 0, 7),
                Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme))
            };
            Grid.SetRow(title, 0);
            root.Children.Add(title);

            _brandToolbarQuickButtons.Clear();

            var toolbarFrame = new Border
            {
                Height = 36,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(3),
                Background = new SolidColorBrush(DockPalette.QuickToolbarFrameBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.QuickToolbarFrameBorder(_isLightTheme)),
                BorderThickness = new Thickness(1)
            };
            _brandQuickToolbarFrame = toolbarFrame;

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var quickStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _brandDockLockButton = CreateToolbarQuickButton(
                BrandMenuIconKind.Lock,
                "锁定工具条移动",
                ToggleDockMovementLock);
            quickStack.Children.Add(_brandDockLockButton);
            _brandDockExpandButton = CreateToolbarQuickButton(
                BrandMenuIconKind.Expand,
                "展开工具条",
                ToggleDockExpandedMode);
            quickStack.Children.Add(_brandDockExpandButton);
            _brandDockHideButton = CreateToolbarQuickButton(
                BrandMenuIconKind.Hide,
                "隐藏工具条",
                ToggleDockVisibilityFromBrandMenu);
            quickStack.Children.Add(_brandDockHideButton);
            Grid.SetColumn(quickStack, 0);
            row.Children.Add(quickStack);

            var divider = new Border
            {
                Width = 1,
                Height = 16,
                Margin = new Thickness(8, 6, 6, 6),
                Background = new SolidColorBrush(DockPalette.QuickToolbarDivider(_isLightTheme))
            };
            _brandQuickToolbarDivider = divider;
            Grid.SetColumn(divider, 2);
            row.Children.Add(divider);

            var themePill = CreateThemePill();
            Grid.SetColumn(themePill, 3);
            row.Children.Add(themePill);

            toolbarFrame.Child = row;
            Grid.SetRow(toolbarFrame, 1);
            root.Children.Add(toolbarFrame);
            RefreshToolbarQuickButtons();
            return root;
        }

        private UIElement CreateLauncherHotkeySection()
        {
            var card = new Border
            {
                Margin = new Thickness(4, 14, 4, 0),
                Padding = new Thickness(12),
                Background = new SolidColorBrush(DockPalette.BrandContentCard(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var labelStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            labelStack.Children.Add(new TextBlock
            {
                Text = "启动台快捷键",
                FontSize = 13,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme))
            });
            labelStack.Children.Add(new TextBlock
            {
                Text = "当前 " + GetLauncherHotKeyDisplayText(),
                FontSize = 11,
                Margin = new Thickness(0, 4, 0, 0),
                Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme))
            });
            grid.Children.Add(labelStack);

            var modifierButton = CreateLauncherHotkeyChoiceButton(GetLauncherHotKeyModifierText(), CycleLauncherHotKeyModifier);
            modifierButton.Margin = new Thickness(12, 0, 6, 0);
            Grid.SetColumn(modifierButton, 1);
            grid.Children.Add(modifierButton);

            var keyButton = CreateLauncherHotkeyChoiceButton(GetLauncherHotKeyKeyText(), CycleLauncherHotKeyKey);
            Grid.SetColumn(keyButton, 2);
            grid.Children.Add(keyButton);

            card.Child = grid;
            return card;
        }

        private Button CreateLauncherHotkeyChoiceButton(string text, Action action)
        {
            var button = new Button
            {
                Height = 28,
                MinWidth = 74,
                Padding = new Thickness(10, 0, 10, 0),
                Content = text,
                FontSize = 12,
                Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme)),
                Background = new SolidColorBrush(DockPalette.ToolbarQuickButtonBackground(_isLightTheme)),
                BorderBrush = new SolidColorBrush(DockPalette.ToolbarQuickButtonBorder(_isLightTheme)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Arrow,
                FocusVisualStyle = null
            };
            button.Template = CreatePillButtonTemplate(4);
            button.Click += (sender, args) => action();
            return button;
        }

        private string GetLauncherHotKeyModifierText()
        {
            if (string.Equals(_config.Launcher.HotkeyModifiers, "CtrlAlt", StringComparison.OrdinalIgnoreCase))
            {
                return "Ctrl + Alt";
            }

            return string.Equals(_config.Launcher.HotkeyModifiers, "Ctrl", StringComparison.OrdinalIgnoreCase)
                ? "Ctrl"
                : "Alt";
        }

        private string GetLauncherHotKeyKeyText()
        {
            return string.Equals(_config.Launcher.HotkeyKey, "L", StringComparison.OrdinalIgnoreCase)
                ? "L"
                : "Space";
        }

        private void CycleLauncherHotKeyModifier()
        {
            if (string.Equals(_config.Launcher.HotkeyModifiers, "Alt", StringComparison.OrdinalIgnoreCase))
            {
                _config.Launcher.HotkeyModifiers = "Ctrl";
            }
            else if (string.Equals(_config.Launcher.HotkeyModifiers, "Ctrl", StringComparison.OrdinalIgnoreCase))
            {
                _config.Launcher.HotkeyModifiers = "CtrlAlt";
            }
            else
            {
                _config.Launcher.HotkeyModifiers = "Alt";
            }

            SaveConfig();
            ResetLauncherHotKeyRegistration();
            RefreshBrandPanelContent();
        }

        private void CycleLauncherHotKeyKey()
        {
            _config.Launcher.HotkeyKey = string.Equals(_config.Launcher.HotkeyKey, "Space", StringComparison.OrdinalIgnoreCase)
                ? "L"
                : "Space";

            SaveConfig();
            ResetLauncherHotKeyRegistration();
            RefreshBrandPanelContent();
        }

        private Button CreateToolbarQuickButton(BrandMenuIconKind iconKind, string tooltip, Action action)
        {
            var button = new Button
            {
                Width = 28,
                Height = 28,
                Margin = new Thickness(0, 0, 4, 0),
                Padding = new Thickness(0),
                Content = CreateBrandMenuIcon(iconKind, DockPalette.MenuIcon(_isLightTheme)),
                ToolTip = tooltip,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            button.Template = CreateToolbarQuickButtonTemplate();
            button.Click += (sender, args) => action();
            _brandToolbarQuickButtons.Add(button);
            return button;
        }

        private UIElement CreateThemePill()
        {
            var button = new Button
            {
                Height = 26,
                Width = 52,
                Padding = new Thickness(0),
                Background = new SolidColorBrush(DockPalette.ThemeTrackBackground(_isLightTheme)),
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                FocusVisualStyle = null,
                Cursor = System.Windows.Input.Cursors.Arrow
            };
            button.Template = CreateThemePillButtonTemplate();
            _brandThemeButton = button;

            var grid = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Center
            };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _brandThemeSunSlot = CreateThemePillSlot(BrandMenuIconKind.Sun, true);
            Grid.SetColumn(_brandThemeSunSlot, 0);
            grid.Children.Add(_brandThemeSunSlot);

            _brandThemeMoonSlot = CreateThemePillSlot(BrandMenuIconKind.Moon, false);
            Grid.SetColumn(_brandThemeMoonSlot, 1);
            grid.Children.Add(_brandThemeMoonSlot);

            button.Content = grid;
            button.Click += (sender, args) => ToggleDockThemeFromBrandMenu();
            RefreshThemePill();
            return button;
        }

        private Border CreateThemePillSlot(BrandMenuIconKind iconKind, bool lightSlot)
        {
            var border = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(13),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = CreateBrandMenuIcon(iconKind, DockPalette.MenuIcon(_isLightTheme))
            };
            return border;
        }

        private static string GetBrandAvatarText()
        {
            var name = System.Environment.UserName;
            if (string.IsNullOrWhiteSpace(name))
            {
                return "企";
            }

            return name.Length >= 2 ? name.Substring(0, 2).ToUpperInvariant() : name.ToUpperInvariant();
        }

        private static UIElement CreateBrandChevron()
        {
            return new TextBlock
            {
                Text = "›",
                Width = 14,
                FontSize = 18,
                Foreground = new SolidColorBrush(Color.FromRgb(111, 116, 123)),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Right
            };
        }

        private static Viewbox CreateBrandMenuIcon(BrandMenuIconKind iconKind, Color color, bool filledStyle = false)
        {
            return CreateIconParkIcon(GetIconParkName(iconKind), color, 17, filledStyle);
        }

        private static Viewbox CreateBrandSidebarIcon(BrandMenuIconKind iconKind, Color color, bool filledStyle = false)
        {
            return CreateIconParkIcon(GetIconParkName(iconKind), color, 17, filledStyle, 3);
        }

        private static Viewbox CreateBrandCaptionMenuIcon(BrandMenuIconKind iconKind, Color color, bool filledStyle)
        {
            var icon = CreateIconParkIcon(GetIconParkName(iconKind), color, 15, filledStyle);
            icon.IsHitTestVisible = false;
            return icon;
        }

        private UIElement CreateBrandSeparator()
        {
            return new Border
            {
                Height = 1,
                Margin = new Thickness(4, 7, 4, 7),
                Background = new SolidColorBrush(DockPalette.Separator(_isLightTheme))
            };
        }

        private void ToggleDockThemeFromBrandMenu()
        {
            SetThemeMode(_isLightTheme ? "dark" : "light");
            RefreshBrandSwitches();
        }

        private void ToggleDockVisibilityFromBrandMenu()
        {
            CloseBrandPopup();
            Hide();
        }

        private void ToggleDockMovementLock()
        {
            _dockMovementLocked = !_dockMovementLocked;
            RefreshToolbarQuickButtons();
            _logger.Info("Addon split floating dock movement lock toggled: " + (_dockMovementLocked ? "locked" : "unlocked"));
        }

        private void ToggleDockExpandedMode()
        {
            var nextMode = _dockDisplayMode == DockDisplayMode.IconText ? DockDisplayMode.Icon : DockDisplayMode.IconText;
            SetDockPreferences(nextMode == DockDisplayMode.IconText ? "IconText" : "Icon", "Horizontal");
            RefreshToolbarQuickButtons();
        }

        private void RefreshBrandSwitches()
        {
            RefreshThemePill();
            RefreshToolbarQuickButtons();
        }

        private void RefreshThemePill()
        {
            if (_brandThemeButton != null)
            {
                _brandThemeButton.Background = new SolidColorBrush(DockPalette.ThemeTrackBackground(_isLightTheme));
                _brandThemeButton.BorderBrush = Brushes.Transparent;
            }

            if (_brandThemeSunSlot != null)
            {
                var active = _isLightTheme;
                _brandThemeSunSlot.Background = active
                    ? new SolidColorBrush(DockPalette.ActiveIcon)
                    : Brushes.Transparent;
                _brandThemeSunSlot.Child = CreateBrandMenuIcon(
                    BrandMenuIconKind.Sun,
                    active ? Colors.White : DockPalette.ThemeInactiveIcon(_isLightTheme));
            }

            if (_brandThemeMoonSlot != null)
            {
                var active = !_isLightTheme;
                _brandThemeMoonSlot.Background = active
                    ? new SolidColorBrush(DockPalette.ActiveIcon)
                    : Brushes.Transparent;
                _brandThemeMoonSlot.Child = CreateBrandMenuIcon(
                    BrandMenuIconKind.Moon,
                    active ? Colors.White : DockPalette.ThemeInactiveIcon(_isLightTheme));
            }
        }

        private void RefreshToolbarQuickButtons()
        {
            if (_brandQuickToolbarFrame != null)
            {
                _brandQuickToolbarFrame.Background = new SolidColorBrush(DockPalette.QuickToolbarFrameBackground(_isLightTheme));
                _brandQuickToolbarFrame.BorderBrush = new SolidColorBrush(DockPalette.QuickToolbarFrameBorder(_isLightTheme));
            }

            if (_brandQuickToolbarDivider != null)
            {
                _brandQuickToolbarDivider.Background = new SolidColorBrush(DockPalette.QuickToolbarDivider(_isLightTheme));
            }

            foreach (var button in _brandToolbarQuickButtons)
            {
                button.Background = Brushes.Transparent;
                button.BorderBrush = Brushes.Transparent;
            }

            if (_brandDockLockButton != null)
            {
                _brandDockLockButton.Content = CreateBrandMenuIcon(
                    _dockMovementLocked ? BrandMenuIconKind.Lock : BrandMenuIconKind.Unlock,
                    DockPalette.MenuIcon(_isLightTheme));
                _brandDockLockButton.ToolTip = _dockMovementLocked ? "解锁工具条移动" : "锁定工具条移动";
            }

            if (_brandDockExpandButton != null)
            {
                var expanded = _dockDisplayMode == DockDisplayMode.IconText;
                _brandDockExpandButton.Content = CreateBrandMenuIcon(
                    expanded ? BrandMenuIconKind.Collapse : BrandMenuIconKind.Expand,
                    DockPalette.MenuIcon(_isLightTheme));
                _brandDockExpandButton.ToolTip = expanded ? "收起工具条" : "展开工具条";
            }

            if (_brandDockHideButton != null)
            {
                _brandDockHideButton.Content = CreateBrandMenuIcon(
                    BrandMenuIconKind.Hide,
                    DockPalette.MenuIcon(_isLightTheme));
            }

            _dockLockButton.ToolTip = _dockMovementLocked ? "解锁工具条移动" : "锁定工具条移动";
            _dockLockButton.Tag = _dockMovementLocked ? DockIconKind.Lock : DockIconKind.Unlock;
            _dockLockButton.Content = CreateDockButtonContent(
                _dockMovementLocked ? DockIconKind.Lock : DockIconKind.Unlock,
                Convert.ToString(_dockLockButton.ToolTip) ?? string.Empty,
                GetDockButtonIconColor(_dockMovementLocked ? DockIconKind.Lock : DockIconKind.Unlock));

            var dockExpanded = _dockDisplayMode == DockDisplayMode.IconText;
            _dockExpandButton.ToolTip = dockExpanded ? "收起工具条" : "展开工具条";
            _dockExpandButton.Tag = dockExpanded ? DockIconKind.Collapse : DockIconKind.Expand;
            _dockExpandButton.Content = CreateDockButtonContent(
                dockExpanded ? DockIconKind.Collapse : DockIconKind.Expand,
                Convert.ToString(_dockExpandButton.ToolTip) ?? string.Empty,
                GetDockButtonIconColor(dockExpanded ? DockIconKind.Collapse : DockIconKind.Expand));

            _closeButton.ToolTip = "关闭";
            _closeButton.Tag = DockIconKind.Close;
            _closeButton.Content = CreateDockButtonContent(
                DockIconKind.Close,
                Convert.ToString(_closeButton.ToolTip) ?? string.Empty,
                GetDockButtonIconColor(DockIconKind.Close));
        }

        private void ApplyBrandPopupTheme()
        {
            if (_brandPopupFrame != null)
            {
                _brandPopupFrame.Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme));
                _brandPopupFrame.BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme));
                RefreshBrandPopupTextColors(_brandPopupFrame);
            }

            if (_brandPanelFrame != null)
            {
                _brandPanelFrame.Background = new SolidColorBrush(DockPalette.PopupBackground(_isLightTheme));
                _brandPanelFrame.BorderBrush = new SolidColorBrush(DockPalette.PopupBorder(_isLightTheme));
                RefreshBrandPopupTextColors(_brandPanelFrame);
            }

            if (_brandSidebarFrame != null)
            {
                _brandSidebarFrame.Background = new SolidColorBrush(DockPalette.BrandSidebarBackground(_isLightTheme));
                _brandSidebarFrame.BorderBrush = new SolidColorBrush(DockPalette.BrandSidebarBorder(_isLightTheme));
            }

            RefreshBrandSidebarButtons();
            RefreshBrandPanelContent();
            RefreshBrandSwitches();
            RefreshLauncherPinnedDockButtons();
            if (_launcherWindow != null)
            {
                _launcherWindow.Content = CreateLauncherContent();
                RefreshLauncherContent();
            }
        }

        private void RefreshBrandPopupTextColors(DependencyObject root)
        {
            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var index = 0; index < count; index++)
            {
                var child = VisualTreeHelper.GetChild(root, index);
                if (child is TextBlock textBlock)
                {
                    var tag = Convert.ToString(textBlock.Tag);
                    if (string.Equals(tag, "brand-primary", StringComparison.Ordinal))
                    {
                        textBlock.Foreground = new SolidColorBrush(DockPalette.Text(_isLightTheme));
                    }
                    else if (string.Equals(tag, "brand-secondary", StringComparison.Ordinal))
                    {
                        textBlock.Foreground = new SolidColorBrush(DockPalette.SecondaryText(_isLightTheme));
                    }
                    else if (string.Equals(tag, "brand-tertiary", StringComparison.Ordinal))
                    {
                        textBlock.Foreground = new SolidColorBrush(DockPalette.TertiaryText(_isLightTheme));
                    }
                    else if (string.Equals(tag, "brand-switch-glyph", StringComparison.Ordinal))
                    {
                        textBlock.Foreground = new SolidColorBrush(DockPalette.SwitchGlyph(_isLightTheme));
                    }
                }

                RefreshBrandPopupTextColors(child);
            }
        }

        private static ControlTemplate CreateBrandMenuButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(
                Control.BackgroundProperty,
                new SolidColorBrush(Color.FromArgb(26, 7, 193, 96))));
            template.Triggers.Add(hover);
            return template;
        }

        private static ControlTemplate CreateBrandSidebarButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        private static ControlTemplate CreateBrandActionButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        private static ControlTemplate CreatePillButtonTemplate(double radius)
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        private static ControlTemplate CreateBrandAiProviderCardButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        private static ControlTemplate CreateTransparentButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        private static ControlTemplate CreateStretchTransparentButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Stretch);
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        private static ControlTemplate CreateCenteredTransparentButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        private static ControlTemplate CreateBrandBackIconButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromArgb(32, 255, 255, 255))));
            template.Triggers.Add(hover);
            return template;
        }

        private static ControlTemplate CreateBrandAiModelInlineIconButtonTemplate(Color hoverBackground)
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(hoverBackground)));
            template.Triggers.Add(hover);
            return template;
        }

        private static ControlTemplate CreateToolbarQuickButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(
                Control.BackgroundProperty,
                new SolidColorBrush(Color.FromArgb(20, 255, 255, 255))));
            template.Triggers.Add(hover);
            return template;
        }

        private static ControlTemplate CreateBrandPanelCaptionButtonTemplate(bool close)
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(0));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        private static ControlTemplate CreateThemePillButtonTemplate()
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            presenter.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.AppendChild(presenter);
            template.VisualTree = border;
            return template;
        }

        private FrameworkElement CreateDockButtonContent(DockIconKind iconKind, string label, Color color)
        {
            if (_dockDisplayMode == DockDisplayMode.Icon || IsCompactDockButton(iconKind))
            {
                return CreateDockIcon(iconKind, color);
            }

            var stack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(CreateDockIcon(iconKind, color));
            stack.Children.Add(new TextBlock
            {
                Text = label,
                Margin = new Thickness(5, 0, 0, 0),
                FontSize = 13,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(color),
                VerticalAlignment = VerticalAlignment.Center
            });
            return stack;
        }

        private static bool IsCompactDockButton(DockIconKind iconKind)
        {
            return iconKind == DockIconKind.Brand
                || iconKind == DockIconKind.Launcher
                || iconKind == DockIconKind.Workspace
                || iconKind == DockIconKind.Ai
                || iconKind == DockIconKind.OpenDocumentFolder
                || iconKind == DockIconKind.Lock
                || iconKind == DockIconKind.Unlock
                || iconKind == DockIconKind.Expand
                || iconKind == DockIconKind.Collapse
                || iconKind == DockIconKind.Hide
                || iconKind == DockIconKind.Close;
        }

        private static Viewbox CreateDockIcon(DockIconKind iconKind, Color color)
        {
            return CreateIconParkIcon(GetIconParkName(iconKind), color, DockIconSize);
        }

        private static ControlTemplate CreateDockButtonTemplate(bool active)
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;

            return template;
        }

        private static string GetIconParkName(DockIconKind iconKind)
        {
            switch (iconKind)
            {
                case DockIconKind.Brand:
                    return "Application";
                case DockIconKind.Launcher:
                    return "AllApplication";
                case DockIconKind.Workspace:
                    // 四宫格布局，对应「工作台」单栏面板。
                    return "LayoutFour";
                case DockIconKind.My:
                    return "User";
                case DockIconKind.Tools:
                    return "Tool";
                case DockIconKind.Ai:
                    return "Robot";
                case DockIconKind.OpenDocumentFolder:
                    return "FolderOpen";
                case DockIconKind.Lock:
                    return "Lock";
                case DockIconKind.Unlock:
                    return "Unlock";
                case DockIconKind.Expand:
                    return "FullScreen";
                case DockIconKind.Collapse:
                    return "OffScreen";
                case DockIconKind.Hide:
                    return "PreviewClose";
                case DockIconKind.Close:
                    return "Close";
                default:
                    return "Application";
            }
        }

        private static string GetIconParkName(BrandMenuIconKind iconKind)
        {
            switch (iconKind)
            {
                case BrandMenuIconKind.User:
                    return "User";
                case BrandMenuIconKind.Market:
                    return "ShoppingBag";
                case BrandMenuIconKind.Asset:
                    return "Wallet";
                case BrandMenuIconKind.Toolbar:
                    return "HamburgerButton";
                case BrandMenuIconKind.Settings:
                    return "Setting";
                case BrandMenuIconKind.Info:
                    return "Info";
                case BrandMenuIconKind.Help:
                    return "Help";
                case BrandMenuIconKind.Moon:
                    return "Moon";
                case BrandMenuIconKind.Sun:
                    return "Sun";
                case BrandMenuIconKind.Lock:
                    return "Lock";
                case BrandMenuIconKind.Unlock:
                    return "Unlock";
                case BrandMenuIconKind.Expand:
                    return "FullScreen";
                case BrandMenuIconKind.Collapse:
                    return "OffScreen";
                case BrandMenuIconKind.Hide:
                    return "PreviewClose";
                case BrandMenuIconKind.Logout:
                    return "Logout";
                case BrandMenuIconKind.Launcher:
                    return "AllApplication";
                case BrandMenuIconKind.Wand:
                    return "Magic";
                case BrandMenuIconKind.Center:
                    return "CenterAlignment";
                case BrandMenuIconKind.Cleanup:
                    return "Delete";
                case BrandMenuIconKind.Ruler:
                    return "Ruler";
                case BrandMenuIconKind.Export:
                    return "Export";
                case BrandMenuIconKind.Layout:
                    return "LayoutFour";
                case BrandMenuIconKind.Font:
                    return "Text";
                case BrandMenuIconKind.View:
                    return "ViewGridList";
                case BrandMenuIconKind.Edit:
                    return "Edit";
                case BrandMenuIconKind.Pin:
                    return "Pushpin";
                case BrandMenuIconKind.Favorite:
                    return "Star";
                case BrandMenuIconKind.Group:
                    return "Group";
                case BrandMenuIconKind.Copy:
                    return "Copy";
                case BrandMenuIconKind.Remove:
                    return "DeleteFive";
                case BrandMenuIconKind.Search:
                    return "Search";
                case BrandMenuIconKind.Top:
                    return "ToTop";
                default:
                    return "Application";
            }
        }

        private static Viewbox CreateIconParkIcon(string iconName, Color color, double size, bool filledStyle = false, double strokeThickness = 4)
        {
            var canvas = new Canvas
            {
                Width = 48,
                Height = 48
            };

            var previousFilledStyle = _iconParkFilledStyle;
            var previousStrokeThickness = _iconParkStrokeThickness;
            _iconParkFilledStyle = filledStyle;
            _iconParkStrokeThickness = strokeThickness;
            try
            {
                AddIconParkPaths(canvas, iconName, color);
            }
            finally
            {
                _iconParkFilledStyle = previousFilledStyle;
                _iconParkStrokeThickness = previousStrokeThickness;
            }

            return new Viewbox
            {
                Width = size,
                Height = size,
                Child = canvas
            };
        }

        private static void AddIconParkPath(Canvas canvas, string data, Color color, bool filled)
        {
            var brush = new SolidColorBrush(color);
            var fillPath = filled || _iconParkFilledStyle;
            canvas.Children.Add(new Path
            {
                Data = Geometry.Parse(data),
                Stroke = filled && !_iconParkFilledStyle ? Brushes.Transparent : brush,
                StrokeThickness = _iconParkStrokeThickness <= 0 ? 4 : _iconParkStrokeThickness,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = fillPath ? brush : Brushes.Transparent
            });
        }

        private static void AddIconParkPaths(Canvas canvas, string iconName, Color color)
        {
            switch (iconName)
            {
                case "Application":
                    AddIconParkPath(canvas, "M40.0391 22V42H8.03906V22", color, false);
                    AddIconParkPath(canvas, "M5.84231 13.7766C4.31276 17.7377 7.26307 22 11.5092 22C14.8229 22 17.5276 19.3137 17.5276 16C17.5276 19.3137 20.2139 22 23.5276 22H24.546C27.8597 22 30.546 19.3137 30.546 16C30.546 19.3137 33.2518 22 36.5655 22C40.8139 22 43.767 17.7352 42.2362 13.7723L39.2337 6H8.84523L5.84231 13.7766Z", color, false);
                    break;
                case "AllApplication":
                    AddIconParkPath(canvas, "M18 6H8C6.89543 6 6 6.89543 6 8V18C6 19.1046 6.89543 20 8 20H18C19.1046 20 20 19.1046 20 18V8C20 6.89543 19.1046 6 18 6Z", color, false);
                    AddIconParkPath(canvas, "M18 28H8C6.89543 28 6 28.8954 6 30V40C6 41.1046 6.89543 42 8 42H18C19.1046 42 20 41.1046 20 40V30C20 28.8954 19.1046 28 18 28Z", color, false);
                    AddIconParkPath(canvas, "M40 6H30C28.8954 6 28 6.89543 28 8V18C28 19.1046 28.8954 20 30 20H40C41.1046 20 42 19.1046 42 18V8C42 6.89543 41.1046 6 40 6Z", color, false);
                    AddIconParkPath(canvas, "M40 28H30C28.8954 28 28 28.8954 28 30V40C28 41.1046 28.8954 42 30 42H40C41.1046 42 42 41.1046 42 40V30C42 28.8954 41.1046 28 40 28Z", color, false);
                    break;
                case "User":
                    AddIconParkPath(canvas, "M16 12A8 8 0 1 0 32 12A8 8 0 1 0 16 12Z", color, false);
                    AddIconParkPath(canvas, "M42 44C42 34.0589 33.9411 26 24 26C14.0589 26 6 34.0589 6 44", color, false);
                    break;
                case "Tool":
                    AddIconParkPath(canvas, "M44 16C44 22.6274 38.6274 28 32 28C29.9733 28 28.0639 27.4975 26.3896 26.6104L9 44L4 39L21.3896 21.6104C20.5025 19.9361 20 18.0267 20 16C20 9.37258 25.3726 4 32 4C34.0267 4 35.9361 4.50245 37.6104 5.38959L30 13L35 18L42.6104 10.3896C43.4975 12.0639 44 13.9733 44 16Z", color, false);
                    break;
                case "Robot":
                    AddIconParkPath(canvas, "M11 17H37A2 2 0 0 1 39 19V41A2 2 0 0 1 37 43H11A2 2 0 0 1 9 41V19A2 2 0 0 1 11 17Z", color, false);
                    AddIconParkPath(canvas, "M33 9L28 17", color, false);
                    AddIconParkPath(canvas, "M15 9L20 17", color, false);
                    AddIconParkPath(canvas, "M32 7A2 2 0 1 0 36 7A2 2 0 1 0 32 7Z", color, false);
                    AddIconParkPath(canvas, "M12 7A2 2 0 1 0 16 7A2 2 0 1 0 12 7Z", color, false);
                    AddIconParkPath(canvas, "M20 24H28A4 4 0 0 1 32 28V28A4 4 0 0 1 28 32H20A4 4 0 0 1 16 28V28A4 4 0 0 1 20 24Z", color, false);
                    AddIconParkPath(canvas, "M9 24H4V34H9", color, false);
                    AddIconParkPath(canvas, "M39 24H44V34H39", color, false);
                    break;
                case "FolderOpen":
                    AddIconParkPath(canvas, "M4 9V41L9 21H39.5V15C39.5 13.8954 38.6046 13 37.5 13H24L19 7H6C4.89543 7 4 7.89543 4 9Z", color, false);
                    AddIconParkPath(canvas, "M40 41L44 21H8.8125L4 41H40Z", color, false);
                    break;
                case "Lock":
                    AddIconParkPath(canvas, "M8 22H40A2 2 0 0 1 42 24V42A2 2 0 0 1 40 44H8A2 2 0 0 1 6 42V24A2 2 0 0 1 8 22Z", color, false);
                    AddIconParkPath(canvas, "M14 22V14C14 8.47715 18.4772 4 24 4C29.5228 4 34 8.47715 34 14V22", color, false);
                    AddIconParkPath(canvas, "M24 30V36", color, false);
                    break;
                case "Unlock":
                    AddIconParkPath(canvas, "M9 22.0476H39A2 2 0 0 1 41 24.0476V42.0476A2 2 0 0 1 39 44.0476H9A2 2 0 0 1 7 42.0476V24.0476A2 2 0 0 1 9 22.0476Z", color, false);
                    AddIconParkPath(canvas, "M14 22V14.0047C13.9948 8.87022 17.9227 4.56718 23.0859 4.05117C28.249 3.53516 32.9673 6.97408 34 12.0059", color, false);
                    AddIconParkPath(canvas, "M24 30V36", color, false);
                    break;
                case "FullScreen":
                    AddIconParkPath(canvas, "M33 6H42V15", color, false);
                    AddIconParkPath(canvas, "M42 33V42H33", color, false);
                    AddIconParkPath(canvas, "M15 42H6V33", color, false);
                    AddIconParkPath(canvas, "M6 15V6H15", color, false);
                    break;
                case "OffScreen":
                    AddIconParkPath(canvas, "M33 6V15H42", color, false);
                    AddIconParkPath(canvas, "M15 6V15H6", color, false);
                    AddIconParkPath(canvas, "M15 42V33H6", color, false);
                    AddIconParkPath(canvas, "M33 42V33H41.8995", color, false);
                    break;
                case "PreviewClose":
                    AddIconParkPath(canvas, "M6 16C6.63472 17.2193 7.59646 18.3504 8.82276 19.3554C12.261 22.1733 17.779 24 24 24C30.221 24 35.739 22.1733 39.1772 19.3554C40.4035 18.3504 41.3653 17.2193 42 16", color, false);
                    AddIconParkPath(canvas, "M28.9775 24L31.048 31.7274", color, false);
                    AddIconParkPath(canvas, "M37.3535 21.3536L43.0103 27.0104", color, false);
                    AddIconParkPath(canvas, "M5.00004 27.0103L10.6569 21.3534", color, false);
                    AddIconParkPath(canvas, "M16.9278 31.7276L18.9983 24.0001", color, false);
                    break;
                case "Close":
                    AddIconParkPath(canvas, "M8 8L40 40", color, false);
                    AddIconParkPath(canvas, "M8 40L40 8", color, false);
                    break;
                case "ShoppingBag":
                    AddIconParkPath(canvas, "M5 17H43L38.8 43H9.2L5 17Z", color, false);
                    AddIconParkPath(canvas, "M35 17C35 10.3726 30.0751 5 24 5C17.9249 5 13 10.3726 13 17", color, false);
                    AddIconParkPath(canvas, "M15 26A2 2 0 1 0 19 26A2 2 0 1 0 15 26Z", color, true);
                    AddIconParkPath(canvas, "M18 33C18 33 20 36 24 36C28 36 30 33 30 33", color, false);
                    AddIconParkPath(canvas, "M29 26A2 2 0 1 0 33 26A2 2 0 1 0 29 26Z", color, true);
                    break;
                case "Wallet":
                    AddIconParkPath(canvas, "M17.982 11.9689L31.7846 4L36.397 11.9889L17.982 11.9689Z", color, false);
                    AddIconParkPath(canvas, "M4 14C4 12.8954 4.89543 12 6 12H42C43.1046 12 44 12.8954 44 14V42C44 43.1046 43.1046 44 42 44H6C4.89543 44 4 43.1046 4 42V14Z", color, false);
                    AddIconParkPath(canvas, "M35.25 33H44V23H35.25C32.3505 23 30 25.2386 30 28C30 30.7614 32.3505 33 35.25 33Z", color, false);
                    AddIconParkPath(canvas, "M44 16.5V40.5", color, false);
                    break;
                case "HamburgerButton":
                    AddIconParkPath(canvas, "M7.94971 11.9497H39.9497", color, false);
                    AddIconParkPath(canvas, "M7.94971 23.9497H39.9497", color, false);
                    AddIconParkPath(canvas, "M7.94971 35.9497H39.9497", color, false);
                    break;
                case "Setting":
                    AddIconParkPath(canvas, "M36.686 15.171C37.9364 16.9643 38.8163 19.0352 39.2147 21.2727H44V26.7273H39.2147C38.8163 28.9648 37.9364 31.0357 36.686 32.829L40.0706 36.2137L36.2137 40.0706L32.829 36.686C31.0357 37.9364 28.9648 38.8163 26.7273 39.2147V44H21.2727V39.2147C19.0352 38.8163 16.9643 37.9364 15.171 36.686L11.7863 40.0706L7.92939 36.2137L11.314 32.829C10.0636 31.0357 9.18372 28.9648 8.78533 26.7273H4V21.2727H8.78533C9.18372 19.0352 10.0636 16.9643 11.314 15.171L7.92939 11.7863L11.7863 7.92939L15.171 11.314C16.9643 10.0636 19.0352 9.18372 21.2727 8.78533V4H26.7273V8.78533C28.9648 9.18372 31.0357 10.0636 32.829 11.314L36.2137 7.92939L40.0706 11.7863L36.686 15.171Z", color, false);
                    AddIconParkPath(canvas, "M24 29C26.7614 29 29 26.7614 29 24C29 21.2386 26.7614 19 24 19C21.2386 19 19 21.2386 19 24C19 26.7614 21.2386 29 24 29Z", color, false);
                    break;
                case "Info":
                    AddIconParkPath(canvas, "M24 44C29.5228 44 34.5228 41.7614 38.1421 38.1421C41.7614 34.5228 44 29.5228 44 24C44 18.4772 41.7614 13.4772 38.1421 9.85786C34.5228 6.23858 29.5228 4 24 4C18.4772 4 13.4772 6.23858 9.85786 9.85786C6.23858 13.4772 4 18.4772 4 24C4 29.5228 6.23858 34.5228 9.85786 38.1421C13.4772 41.7614 18.4772 44 24 44Z", color, false);
                    AddIconParkPath(canvas, "M24 11C25.3807 11 26.5 12.1193 26.5 13.5C26.5 14.8807 25.3807 16 24 16C22.6193 16 21.5 14.8807 21.5 13.5C21.5 12.1193 22.6193 11 24 11Z", color, true);
                    AddIconParkPath(canvas, "M24.5 34V20H23.5H22.5", color, false);
                    AddIconParkPath(canvas, "M21 34H28", color, false);
                    break;
                case "Help":
                    AddIconParkPath(canvas, "M24 44C29.5228 44 34.5228 41.7614 38.1421 38.1421C41.7614 34.5228 44 29.5228 44 24C44 18.4772 41.7614 13.4772 38.1421 9.85786C34.5228 6.23858 29.5228 4 24 4C18.4772 4 13.4772 6.23858 9.85786 9.85786C6.23858 13.4772 4 18.4772 4 24C4 29.5228 6.23858 34.5228 9.85786 38.1421C13.4772 41.7614 18.4772 44 24 44Z", color, false);
                    AddIconParkPath(canvas, "M24 28.6248V24.6248C27.3137 24.6248 30 21.9385 30 18.6248C30 15.3111 27.3137 12.6248 24 12.6248C20.6863 12.6248 18 15.3111 18 18.6248", color, false);
                    AddIconParkPath(canvas, "M24 37.6248C25.3807 37.6248 26.5 36.5055 26.5 35.1248C26.5 33.7441 25.3807 32.6248 24 32.6248C22.6193 32.6248 21.5 33.7441 21.5 35.1248C21.5 36.5055 22.6193 37.6248 24 37.6248Z", color, true);
                    break;
                case "Moon":
                    AddIconParkPath(canvas, "M28.0527 4.41085C22.5828 5.83695 18.5455 10.8106 18.5455 16.7273C18.5455 23.7564 24.2436 29.4545 31.2727 29.4545C37.1894 29.4545 42.1631 25.4172 43.5891 19.9473C43.8585 21.256 44 22.6115 44 24C44 35.0457 35.0457 44 24 44C12.9543 44 4 35.0457 4 24C4 12.9543 12.9543 4 24 4C25.3885 4 26.744 4.14149 28.0527 4.41085Z", color, false);
                    break;
                case "Sun":
                    AddIconParkPath(canvas, "M9.15039 9.15088L11.3778 11.3783", color, false);
                    AddIconParkPath(canvas, "M3 24H6.15", color, false);
                    AddIconParkPath(canvas, "M9.15039 38.8495L11.3778 36.6221", color, false);
                    AddIconParkPath(canvas, "M38.8495 38.8495L36.6221 36.6221", color, false);
                    AddIconParkPath(canvas, "M44.9996 24H41.8496", color, false);
                    AddIconParkPath(canvas, "M38.8495 9.15088L36.6221 11.3783", color, false);
                    AddIconParkPath(canvas, "M24 3V6.15", color, false);
                    AddIconParkPath(canvas, "M24 36C30.6274 36 36 30.6274 36 24C36 17.3726 30.6274 12 24 12C17.3726 12 12 17.3726 12 24C12 30.6274 17.3726 36 24 36Z", color, false);
                    AddIconParkPath(canvas, "M24 45.0001V41.8501", color, false);
                    break;
                case "Logout":
                    AddIconParkPath(canvas, "M23.9917 6H6V42H24", color, false);
                    AddIconParkPath(canvas, "M33 33L42 24L33 15", color, false);
                    AddIconParkPath(canvas, "M16 23.9917H42", color, false);
                    break;
                case "Magic":
                    AddIconParkPath(canvas, "M20.1005 8.1005L24.3431 12.3431M30 4V10V4ZM39.8995 8.1005L35.6569 12.3431L39.8995 8.1005ZM44 18H38H44ZM39.8995 27.8995L35.6569 23.6569L39.8995 27.8995ZM30 32V26V32ZM20.1005 27.8995L24.3431 23.6569L20.1005 27.8995ZM16 18H22H16Z", color, false);
                    AddIconParkPath(canvas, "M29.5856 18.4143L5.54395 42.4559", color, false);
                    break;
                case "CenterAlignment":
                    AddIconParkPath(canvas, "M6 14L42 14", color, false);
                    AddIconParkPath(canvas, "M12 24L36 24", color, false);
                    AddIconParkPath(canvas, "M20 34H28", color, false);
                    break;
                case "Delete":
                    AddIconParkPath(canvas, "M9 10V44H39V10H9Z", color, false);
                    AddIconParkPath(canvas, "M20 20V33", color, false);
                    AddIconParkPath(canvas, "M28 20V33", color, false);
                    AddIconParkPath(canvas, "M4 10H44", color, false);
                    AddIconParkPath(canvas, "M16 10L19.289 4H28.7771L32 10H16Z", color, false);
                    break;
                case "Ruler":
                    AddIconParkPath(canvas, "M44 14L34 4L30.25 7.75L26.5 11.5L19 19L11.5 26.5L7.75 30.25L4 34L14 44L44 14Z", color, false);
                    AddIconParkPath(canvas, "M30.25 7.75L7.75 30.25", color, false);
                    AddIconParkPath(canvas, "M9 29L13 33", color, false);
                    AddIconParkPath(canvas, "M14 24L20 30", color, false);
                    AddIconParkPath(canvas, "M19 19L23 23", color, false);
                    AddIconParkPath(canvas, "M24 14L30 20", color, false);
                    AddIconParkPath(canvas, "M29 9L33 13", color, false);
                    break;
                case "Export":
                    AddIconParkPath(canvas, "M42 27C42 33 38 43 24 43C10 43 6 33 6 27", color, false);
                    AddIconParkPath(canvas, "M24.0078 5.10059V33.0001", color, false);
                    AddIconParkPath(canvas, "M12 17L24 5L36 17", color, false);
                    break;
                case "LayoutFour":
                    AddIconParkPath(canvas, "M9 6H39A3 3 0 0 1 42 9V39A3 3 0 0 1 39 42H9A3 3 0 0 1 6 39V9A3 3 0 0 1 9 6Z", color, false);
                    AddIconParkPath(canvas, "M6 28L24 28", color, false);
                    AddIconParkPath(canvas, "M24 20H42", color, false);
                    AddIconParkPath(canvas, "M6 25V31", color, false);
                    AddIconParkPath(canvas, "M42 17V23", color, false);
                    AddIconParkPath(canvas, "M24 42V6", color, false);
                    AddIconParkPath(canvas, "M21 6H27", color, false);
                    AddIconParkPath(canvas, "M21 42H27", color, false);
                    break;
                case "ViewGridList":
                    AddIconParkPath(canvas, "M9 6H39A3 3 0 0 1 42 9V39A3 3 0 0 1 39 42H9A3 3 0 0 1 6 39V9A3 3 0 0 1 9 6Z", color, false);
                    AddIconParkPath(canvas, "M13 13H21V21H13Z", color, false);
                    AddIconParkPath(canvas, "M13 27H21V35H13Z", color, false);
                    AddIconParkPath(canvas, "M27 28L35 28", color, false);
                    AddIconParkPath(canvas, "M27 35H35", color, false);
                    AddIconParkPath(canvas, "M27 13L35 13", color, false);
                    AddIconParkPath(canvas, "M27 20L35 20", color, false);
                    break;
                case "Text":
                    AddIconParkPath(canvas, "M9 6H39A3 3 0 0 1 42 9V39A3 3 0 0 1 39 42H9A3 3 0 0 1 6 39V9A3 3 0 0 1 9 6Z", color, false);
                    AddIconParkPath(canvas, "M16 19V16H32V19", color, false);
                    AddIconParkPath(canvas, "M22 34H26", color, false);
                    AddIconParkPath(canvas, "M24 18L24 34", color, false);
                    break;
                case "Edit":
                    AddIconParkPath(canvas, "M7 42H43", color, false);
                    AddIconParkPath(canvas, "M11 26.7199V34H18.3172L39 13.3081L31.6951 6L11 26.7199Z", color, false);
                    break;
                case "Pushpin":
                    AddIconParkPath(canvas, "M32 4H16L20 7L16 20C16 20 10 24 10 28H20L24 44L28 28H38C38 24 34 21.1667 32 20L28 7L32 4Z", color, false);
                    break;
                case "Star":
                    AddIconParkPath(canvas, "M23.9986 5L17.8856 17.4776L4 19.4911L14.0589 29.3251L11.6544 43L23.9986 36.4192L36.3454 43L33.9586 29.3251L44 19.4911L30.1913 17.4776L23.9986 5Z", color, false);
                    break;
                case "Group":
                    AddIconParkPath(canvas, "M12 4H4V12H12V4Z", color, false);
                    AddIconParkPath(canvas, "M44 36H36V44H44V36Z", color, false);
                    AddIconParkPath(canvas, "M12 36H4V44H12V36Z", color, false);
                    AddIconParkPath(canvas, "M44 4H36V12H44V4Z", color, false);
                    AddIconParkPath(canvas, "M8 36V12", color, false);
                    AddIconParkPath(canvas, "M40 36V12", color, false);
                    AddIconParkPath(canvas, "M12 8H36", color, false);
                    AddIconParkPath(canvas, "M12 40H36", color, false);
                    AddIconParkPath(canvas, "M16 16H25.6V22.4H32V32H22.4V25.6H16V16Z", color, false);
                    break;
                case "Copy":
                    AddIconParkPath(canvas, "M18 6H36C39.3137 6 42 8.68629 42 12V30C42 33.3137 39.3137 36 36 36H18C14.6863 36 12 33.3137 12 30V12C12 8.68629 14.6863 6 18 6Z", color, false);
                    AddIconParkPath(canvas, "M30 36V38C30 40.2091 28.2091 42 26 42H10C7.79086 42 6 40.2091 6 38V22C6 19.7909 7.79086 18 10 18H12", color, false);
                    break;
                case "DeleteFive":
                    AddIconParkPath(canvas, "M8 11L40 11", color, false);
                    AddIconParkPath(canvas, "M18 5L30 5", color, false);
                    AddIconParkPath(canvas, "M12 17H36V40C36 41.6569 34.6569 43 33 43H15C13.3431 43 12 41.6569 12 40V17Z", color, false);
                    AddIconParkPath(canvas, "M20 25L28 33", color, false);
                    AddIconParkPath(canvas, "M28 25L20 33", color, false);
                    break;
                case "Search":
                    AddIconParkPath(canvas, "M21 38C30.3888 38 38 30.3888 38 21C38 11.6112 30.3888 4 21 4C11.6112 4 4 11.6112 4 21C4 30.3888 11.6112 38 21 38Z", color, false);
                    AddIconParkPath(canvas, "M33.2218 33.2218L44 44", color, false);
                    break;
                case "ToTop":
                    AddIconParkPath(canvas, "M24 42V10", color, false);
                    AddIconParkPath(canvas, "M12 22L24 10L36 22", color, false);
                    AddIconParkPath(canvas, "M10 6H38", color, false);
                    break;
                default:
                    AddIconParkPaths(canvas, "Application", color);
                    break;
            }
        }

        private static Path CreatePath(string data, Color color)
        {
            return new Path
            {
                Data = Geometry.Parse(data),
                Stroke = new SolidColorBrush(color),
                StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = Brushes.Transparent
            };
        }

        private static Line CreateLine(double x1, double y1, double x2, double y2, Color color)
        {
            return new Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Stroke = new SolidColorBrush(color),
                StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
        }

        private static Ellipse CreateEllipse(double left, double top, double width, double height, Color color)
        {
            var ellipse = new Ellipse
            {
                Width = width,
                Height = height,
                Stroke = new SolidColorBrush(color),
                StrokeThickness = 1.6,
                Fill = Brushes.Transparent
            };
            Canvas.SetLeft(ellipse, left);
            Canvas.SetTop(ellipse, top);
            return ellipse;
        }

        private static Rectangle CreateRoundedRectangle(double left, double top, double width, double height, double radius, Color color)
        {
            var rectangle = new Rectangle
            {
                Width = width,
                Height = height,
                RadiusX = radius,
                RadiusY = radius,
                Stroke = new SolidColorBrush(color),
                StrokeThickness = 1.6,
                Fill = Brushes.Transparent
            };
            Canvas.SetLeft(rectangle, left);
            Canvas.SetTop(rectangle, top);
            return rectangle;
        }

        private double GetDockWidth()
        {
            return GetDockHorizontalLength();
        }

        private double GetDockHeight()
        {
            return DockIconHorizontalHeight;
        }

        private double GetDockFrameWidth()
        {
            return GetDockHorizontalLength() - 8;
        }

        private double GetDockButtonWidth()
        {
            if (_dockDisplayMode == DockDisplayMode.Icon)
            {
                return DockButtonSize;
            }

            return DockTextButtonWidth;
        }

        private double GetDockHorizontalLength()
        {
            var expanded = _dockDisplayMode == DockDisplayMode.IconText;
            if (!expanded)
            {
                return 12
                    + (DockCollapsedVisibleButtonCount * DockButtonSize)
                    + (DockCollapsedVisibleSeparatorCount * 11);
            }

            const int staticButtons = 4;
            const int separators = 4;
            return 12
                + (staticButtons * DockButtonSize)
                + (separators * 11)
                + (GetLauncherPinnedDockCount() * DockButtonSize)
                + (GetLauncherRecentDockCount() * DockButtonSize);
        }

        private double GetDockVerticalLength()
        {
            var expanded = _dockDisplayMode == DockDisplayMode.IconText;
            if (!expanded)
            {
                return 12
                    + (DockCollapsedVisibleButtonCount * DockButtonSize)
                    + (DockCollapsedVisibleSeparatorCount * 11);
            }

            const int staticButtons = 4;
            const int separators = 4;
            return 12
                + (staticButtons * DockButtonSize)
                + (separators * 11)
                + (GetLauncherPinnedDockCount() * DockButtonSize)
                + (GetLauncherRecentDockCount() * DockButtonSize);
        }

        private int GetLauncherPinnedDockCount()
        {
            var count = 0;
            foreach (var key in _config.Launcher.PinnedToolKeys)
            {
                var tool = FindLauncherTool(key);
                if (tool != null && !IsLauncherToolRemoved(tool.Key))
                {
                    count++;
                    if (count >= MaxLauncherPinnedDockItems)
                    {
                        break;
                    }
                }
            }

            return count;
        }

        private int GetLauncherRecentDockCount()
        {
            var count = 0;
            foreach (var key in _config.Launcher.RecentToolKeys)
            {
                var tool = FindLauncherTool(key);
                if (tool != null && !IsLauncherToolRemoved(tool.Key))
                {
                    count++;
                    if (count >= MaxLauncherRecentDockItems)
                    {
                        break;
                    }
                }
            }

            return count;
        }

        private static DockDisplayMode ParseDockDisplayMode(string? value)
        {
            return string.Equals(value, "Icon", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "icon", StringComparison.OrdinalIgnoreCase)
                ? DockDisplayMode.Icon
                : DockDisplayMode.IconText;
        }

        private static DockOrientation ParseDockOrientation(string? value)
        {
            return DockOrientation.Horizontal;
        }

        private enum DockIconKind
        {
            Brand,
            Launcher,
            Workspace,
            My,
            Tools,
            Ai,
            OpenDocumentFolder,
            Lock,
            Unlock,
            Expand,
            Collapse,
            Hide,
            Close
        }

        private enum DockDisplayMode
        {
            Icon,
            IconText
        }

        private enum DockOrientation
        {
            Horizontal,
            Vertical
        }

        private enum DockAutoHideEdge
        {
            None,
            Left,
            Right,
            Top,
            Bottom
        }

        private enum BrandPanelSection
        {
            UserCenter,
            Market,
            Assets,
            Settings,
            About,
            Feedback
        }

        private enum BrandMainModule
        {
            AppCenter,
            PersonalCenter
        }

        private enum BrandPersonalPage
        {
            Account,
            Data,
            Team,
            Settings,
            Agent,
            Model
        }

        private enum BrandAiModelDialogPage
        {
            Home,
            Detail
        }

        private enum BrandPanelLayoutMode
        {
            Full,
            TwoColumn,
            DetailOnly
        }

        private enum BrandMenuIconKind
        {
            User,
            Market,
            Asset,
            Toolbar,
            Settings,
            Info,
            Help,
            Moon,
            Sun,
            Lock,
            Unlock,
            Expand,
            Collapse,
            Hide,
            Logout,
            Launcher,
            Wand,
            Center,
            Cleanup,
            Ruler,
            Export,
            Layout,
            Font,
            View,
            Edit,
            Pin,
            Favorite,
            Group,
            Copy,
            Remove,
            Search,
            Top
        }

        private enum LauncherToolMenuScope
        {
            Recent,
            Fixed,
            Market
        }

        private sealed class LauncherTool
        {
            public LauncherTool(string key, string title, string nativeToolKey, BrandMenuIconKind iconKind)
            {
                Key = key;
                Title = title;
                NativeToolKey = nativeToolKey;
                IconKind = iconKind;
            }

            public string Key { get; }
            public string Title { get; }
            public string NativeToolKey { get; }
            public BrandMenuIconKind IconKind { get; }
        }

        private sealed class BrandToolCard
        {
            public BrandToolCard(string title, string description, BrandMenuIconKind iconKind, string actionText)
            {
                Title = title;
                Description = description;
                IconKind = iconKind;
                ActionText = actionText;
            }

            public string Title { get; }
            public string Description { get; }
            public BrandMenuIconKind IconKind { get; }
            public string ActionText { get; }
        }

        private sealed class BrandHeroSlideGroup
        {
            public BrandHeroSlideGroup(string imagePath)
            {
                ImagePath = imagePath;
            }

            public string ImagePath { get; }
        }

        private sealed class BrandHeroSlidePage
        {
            public BrandHeroSlidePage(BrandHeroSlideGroup[] items)
            {
                Items = items;
            }

            public BrandHeroSlideGroup[] Items { get; }
        }

        private sealed class BrandAiProviderTemplate
        {
            public BrandAiProviderTemplate(string provider, string displayName, string modelId, string endpoint)
            {
                Provider = provider;
                DisplayName = displayName;
                ModelId = modelId;
                Endpoint = endpoint;
            }

            public string Provider { get; }
            public string DisplayName { get; }
            public string ModelId { get; }
            public string Endpoint { get; }
        }

        private static class DockPalette
        {
            public static readonly Color ActiveIcon = Color.FromRgb(7, 193, 96);
            public static readonly Color Danger = Color.FromRgb(250, 81, 81);
            public static readonly Color Warning = Color.FromRgb(250, 157, 59);
            public static readonly Color CaptionButtonHover = Color.FromRgb(18, 18, 18);
            public static readonly Color CaptionButtonPressed = Color.FromRgb(0, 0, 0);
            public static readonly Color WindowsCloseHover = Color.FromRgb(232, 17, 35);
            public static readonly Color WindowsClosePressed = Color.FromRgb(153, 25, 36);

            public static Color IconColor(bool light) => light ? Color.FromArgb(140, 0, 0, 0) : Color.FromArgb(128, 255, 255, 255);
            public static Color FrameBackground(bool light) => light ? Color.FromRgb(255, 255, 255) : Color.FromRgb(30, 30, 30);
            public static Color FrameBorder(bool light) => light ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(13, 255, 255, 255);
            public static Color Separator(bool light) => light ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(13, 255, 255, 255);
            public static Color ActiveBackground(bool light) => Color.FromArgb(26, 7, 193, 96);
            public static Color InfoBackground(bool light) => Color.FromArgb(26, 7, 193, 96);
            public static Color InfoBorder(bool light) => Color.FromArgb(77, 7, 193, 96);
            public static Color PopupBackground(bool light) => light ? Color.FromRgb(255, 255, 255) : Color.FromRgb(17, 17, 17);
            public static Color PopupBorder(bool light) => light ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(13, 255, 255, 255);
            public static Color BrandAiDrawerBackground(bool light) => light ? Color.FromRgb(255, 255, 255) : Color.FromRgb(24, 24, 27);
            public static Color BrandAiProviderCard(bool light) => light ? Color.FromRgb(247, 247, 247) : Color.FromRgb(35, 35, 38);
            public static Color BrandSidebarBackground(bool light) => light ? Color.FromRgb(247, 247, 247) : Color.FromRgb(30, 30, 30);
            public static Color BrandSidebarBorder(bool light) => light ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(13, 255, 255, 255);
            public static Color BrandSidebarHover(bool light) => light ? Color.FromArgb(18, 0, 0, 0) : Color.FromRgb(44, 44, 44);
            public static Color BrandTitleSelectorLine(bool light) => light ? Color.FromArgb(31, 0, 0, 0) : Color.FromArgb(38, 255, 255, 255);
            public static Color BrandTitleSelectorMenuBorder(bool light) => light ? Color.FromArgb(77, 0, 0, 0) : Color.FromArgb(102, 255, 255, 255);
            public static Color BrandContentCard(bool light) => light ? Color.FromRgb(247, 247, 247) : Color.FromRgb(30, 30, 30);
            public static Color DrawerPrimaryButtonBackground(bool light) => light ? Color.FromRgb(28, 28, 28) : Color.FromRgb(224, 228, 236);
            public static Color DrawerPrimaryButtonText(bool light) => light ? Color.FromRgb(255, 255, 255) : Color.FromRgb(17, 17, 17);
            public static Color Text(bool light) => light ? Color.FromArgb(230, 0, 0, 0) : Color.FromArgb(204, 255, 255, 255);
            public static Color SecondaryText(bool light) => light ? Color.FromArgb(140, 0, 0, 0) : Color.FromArgb(128, 255, 255, 255);
            public static Color TertiaryText(bool light) => light ? Color.FromArgb(77, 0, 0, 0) : Color.FromArgb(77, 255, 255, 255);
            public static Color MenuIcon(bool light) => light ? Color.FromArgb(140, 0, 0, 0) : Color.FromArgb(178, 255, 255, 255);
            public static Color SwitchTrack(bool light) => Color.FromArgb(26, 7, 193, 96);
            public static Color SwitchThumb(bool light) => ActiveIcon;
            public static Color SwitchGlyph(bool light) => Color.FromRgb(255, 195, 0);
            public static Color QuickButtonBackground(bool light) => light ? Color.FromRgb(247, 247, 247) : Color.FromRgb(25, 25, 25);
            public static Color QuickToolbarFrameBackground(bool light) => light ? Color.FromRgb(247, 247, 247) : Color.FromRgb(18, 18, 18);
            public static Color QuickToolbarFrameBorder(bool light) => light ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(38, 255, 255, 255);
            public static Color QuickToolbarDivider(bool light) => light ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(31, 255, 255, 255);
            public static Color ToolbarQuickButtonBackground(bool light) => light ? Color.FromRgb(255, 255, 255) : Color.FromRgb(31, 31, 31);
            public static Color ToolbarQuickButtonBorder(bool light) => light ? Color.FromArgb(31, 0, 0, 0) : Color.FromArgb(18, 255, 255, 255);
            public static Color LauncherIconTileBackground(bool light) => light ? Color.FromRgb(242, 242, 242) : Color.FromRgb(42, 42, 42);
            public static Color ThemeTrackBackground(bool light) => light ? Color.FromRgb(237, 237, 237) : Color.FromRgb(32, 32, 32);
            public static Color ThemeInactiveIcon(bool light) => light ? Color.FromArgb(77, 0, 0, 0) : Color.FromArgb(77, 255, 255, 255);
        }

        private sealed class AiAssistantPalette
        {
            public Color Panel { get; private set; }
            public Color Header { get; private set; }
            public Color Elevated { get; private set; }
            public Color UserBubble { get; private set; }
            public Color Border { get; private set; }
            public Color Accent { get; private set; }
            public Color Text { get; private set; }
            public Color Secondary { get; private set; }
            public Color Tertiary { get; private set; }

            public static AiAssistantPalette Create(bool light)
            {
                return new AiAssistantPalette
                {
                    Panel = light ? Color.FromRgb(255, 255, 255) : Color.FromRgb(30, 30, 30),
                    Header = light ? Color.FromRgb(255, 255, 255) : Color.FromRgb(30, 30, 30),
                    Elevated = light ? Color.FromRgb(247, 247, 247) : Color.FromRgb(25, 25, 25),
                    UserBubble = Color.FromArgb(26, 7, 193, 96),
                    Border = light ? Color.FromArgb(26, 0, 0, 0) : Color.FromArgb(13, 255, 255, 255),
                    Accent = Color.FromRgb(7, 193, 96),
                    Text = light ? Color.FromArgb(230, 0, 0, 0) : Color.FromArgb(204, 255, 255, 255),
                    Secondary = light ? Color.FromArgb(140, 0, 0, 0) : Color.FromArgb(128, 255, 255, 255),
                    Tertiary = light ? Color.FromArgb(77, 0, 0, 0) : Color.FromArgb(77, 255, 255, 255)
                };
            }
        }

        private void TryCloseWindow(Window window, string name)
        {
            try
            {
                window.Close();
            }
            catch (Exception ex)
            {
                _logger.Error("Addon split floating " + name + " close during dispose failed.", ex);
            }
        }

        private void OnDockClosing(object? sender, CancelEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            _logger.Info("Addon split floating dock close allowed; host owner is shutting down.");
        }

        private void OnPanelClosing(object? sender, CancelEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            _logger.Info("Addon split floating panel close allowed; host owner is shutting down.");
        }

        private void OnAiAssistantClosing(object? sender, CancelEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            _logger.Info("Addon split floating native AI assistant close allowed; host owner is shutting down.");
        }

        private void OnBrandPanelClosing(object? sender, CancelEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            _logger.Info("Addon split floating brand center close allowed; host owner is shutting down.");
        }

        private void OnDockPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (_dockMovementLocked)
            {
                return;
            }

            if (!TryGetCursorPosition(out _dockDragStartPoint))
            {
                return;
            }

            _isDockDragging = true;
            _dockDragStarted = false;
            _dockDragStartLeft = _dockWindow.Left;
            _dockDragStartTop = _dockWindow.Top;
        }

        private void OnDockPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDockDragging || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            if (!TryGetCursorPosition(out var current))
            {
                return;
            }

            var delta = ScreenPixelsToDipDelta(
                current.X - _dockDragStartPoint.X,
                current.Y - _dockDragStartPoint.Y);
            if (!_dockDragStarted && Math.Abs(delta.X) < 4 && Math.Abs(delta.Y) < 4)
            {
                return;
            }

            _dockDragStarted = true;
            if (sender is UIElement element && !element.IsMouseCaptured)
            {
                element.CaptureMouse();
            }

            MoveDockWindow(_dockDragStartLeft + delta.X, _dockDragStartTop + delta.Y);
            e.Handled = true;
        }

        private void OnDockPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (sender is UIElement element && element.IsMouseCaptured)
            {
                element.ReleaseMouseCapture();
            }

            if (_dockDragStarted)
            {
                e.Handled = true;
            }

            _isDockDragging = false;
            _dockDragStarted = false;
            SnapDockToNearestEdge();
        }

        private void OnDockMouseEnter(object sender, MouseEventArgs e)
        {
        }

        private void OnDockMouseLeave(object sender, MouseEventArgs e)
        {
        }

        private void PositionDockWindow()
        {
            SetDockOrientation(_dockOrientation);
            var workArea = GetDockWorkArea();
            MoveDockWindow(
                workArea.Left + (workArea.Width - _dockWindow.Width) / 2,
                workArea.Bottom - _dockWindow.Height - 88);
        }

        private void MoveDockWindow(double left, double top)
        {
            var workArea = GetDockWorkArea();
            var minLeft = workArea.Left + DockEdgeMargin;
            var maxLeft = workArea.Right - _dockWindow.Width - DockEdgeMargin;
            var minTop = GetDockTopTarget(workArea);
            var maxTop = GetDockBottomTarget(workArea, _dockWindow.Height);

            _dockWindow.Left = Clamp(left, minLeft, maxLeft);
            _dockWindow.Top = Clamp(top, minTop, maxTop);
            _dockHiddenToEdge = false;
            _dockAutoHideEdge = DockAutoHideEdge.None;
        }

        private void SnapDockToNearestEdge()
        {
            var workArea = GetDockWorkArea();
            Point? cursorPoint = null;
            if (TryGetCursorPosition(out var cursor))
            {
                cursorPoint = ScreenPixelPointToDipPoint(cursor);
            }

            var dockBounds = new Rect(_dockWindow.Left, _dockWindow.Top, _dockWindow.Width, _dockWindow.Height);
            var edge = ResolveDockSnapEdge(workArea, dockBounds, cursorPoint);
            if (edge == DockAutoHideEdge.None)
            {
                return;
            }

            if (edge == DockAutoHideEdge.Left)
            {
                _dockAutoHideEdge = DockAutoHideEdge.Left;
                SetDockOrientation(DockOrientation.Horizontal);
                _dockWindow.Left = workArea.Left + DockEdgeMargin;
                _dockWindow.Top = Clamp(_dockWindow.Top, GetDockTopTarget(workArea), GetDockBottomTarget(workArea, _dockWindow.Height));
            }
            else if (edge == DockAutoHideEdge.Right)
            {
                _dockAutoHideEdge = DockAutoHideEdge.Right;
                SetDockOrientation(DockOrientation.Horizontal);
                _dockWindow.Left = workArea.Right - _dockWindow.Width - DockEdgeMargin;
                _dockWindow.Top = Clamp(_dockWindow.Top, GetDockTopTarget(workArea), GetDockBottomTarget(workArea, _dockWindow.Height));
            }
            else if (edge == DockAutoHideEdge.Top)
            {
                _dockAutoHideEdge = DockAutoHideEdge.Top;
                SetDockOrientation(DockOrientation.Horizontal);
                _dockWindow.Left = Clamp(_dockWindow.Left, workArea.Left + DockEdgeMargin, workArea.Right - _dockWindow.Width - DockEdgeMargin);
                _dockWindow.Top = GetDockTopTarget(workArea);
            }
            else
            {
                _dockAutoHideEdge = DockAutoHideEdge.Bottom;
                SetDockOrientation(DockOrientation.Horizontal);
                _dockWindow.Left = Clamp(_dockWindow.Left, workArea.Left + DockEdgeMargin, workArea.Right - _dockWindow.Width - DockEdgeMargin);
                _dockWindow.Top = GetDockBottomTarget(workArea, _dockWindow.Height);
            }
        }

        private static DockAutoHideEdge ResolveDockSnapEdge(Rect workArea, Rect dockBounds, Point? cursorPoint)
        {
            if (cursorPoint.HasValue)
            {
                var cursor = cursorPoint.Value;
                var leftPointerDistance = Math.Abs(cursor.X - workArea.Left);
                var rightPointerDistance = Math.Abs(workArea.Right - cursor.X);
                var topPointerDistance = Math.Abs(cursor.Y - workArea.Top);
                var bottomPointerDistance = Math.Abs(workArea.Bottom - cursor.Y);
                var pointerMin = Math.Min(
                    Math.Min(leftPointerDistance, rightPointerDistance),
                    Math.Min(topPointerDistance, bottomPointerDistance));
                if (pointerMin <= DockPointerSnapDistance)
                {
                    if (pointerMin == leftPointerDistance)
                    {
                        return DockAutoHideEdge.Left;
                    }

                    if (pointerMin == rightPointerDistance)
                    {
                        return DockAutoHideEdge.Right;
                    }

                    if (pointerMin == topPointerDistance)
                    {
                        return DockAutoHideEdge.Top;
                    }

                    return DockAutoHideEdge.Bottom;
                }
            }

            var leftTarget = workArea.Left + DockEdgeMargin;
            var rightTarget = workArea.Right - dockBounds.Width - DockEdgeMargin;
            var topTarget = GetDockTopTarget(workArea);
            var bottomTarget = GetDockBottomTarget(workArea, dockBounds.Height);
            var leftDistance = Math.Abs(dockBounds.Left - leftTarget);
            var rightDistance = Math.Abs(dockBounds.Left - rightTarget);
            var topDistance = Math.Abs(dockBounds.Top - topTarget);
            var bottomDistance = Math.Abs(dockBounds.Top - bottomTarget);
            var minDistance = Math.Min(Math.Min(leftDistance, rightDistance), Math.Min(topDistance, bottomDistance));
            if (minDistance > DockSnapDistance)
            {
                return DockAutoHideEdge.None;
            }

            if (minDistance == leftDistance)
            {
                return DockAutoHideEdge.Left;
            }

            if (minDistance == rightDistance)
            {
                return DockAutoHideEdge.Right;
            }

            if (minDistance == topDistance)
            {
                return DockAutoHideEdge.Top;
            }

            return DockAutoHideEdge.Bottom;
        }

        private static double GetDockTopTarget(Rect workArea)
        {
            return workArea.Top + DockDesktopEdgeGap - DockFrameOuterVerticalMargin;
        }

        private static double GetDockBottomTarget(Rect workArea, double dockHeight)
        {
            return workArea.Bottom - DockDesktopEdgeGap - dockHeight + DockFrameOuterVerticalMargin;
        }

        private void HideDockToEdge()
        {
        }

        private void ShowDockFromEdge()
        {
            _dockHiddenToEdge = false;
        }

        private static double Clamp(double value, double min, double max)
        {
            if (max < min)
            {
                return min;
            }

            return Math.Max(min, Math.Min(max, value));
        }

        private void PositionPanelWindow()
        {
            var workArea = GetCorelHostWorkArea(_dockWindow);
            if (_panelWindow.IsVisible)
            {
                MovePanelWindow(_panelWindow.Left, _panelWindow.Top);
                return;
            }

            _panelWindow.Left = workArea.Left + (workArea.Width - _panelWindow.Width) / 2;
            _panelWindow.Top = workArea.Top + (workArea.Height - _panelWindow.Height) / 2 - 48;
        }

        private void MovePanelWindow(double left, double top)
        {
            var workArea = GetCorelHostWorkArea(_panelWindow.IsVisible ? _panelWindow : _dockWindow);
            var minLeft = workArea.Left - _panelWindow.Width + 80;
            var maxLeft = workArea.Right - 80;
            var minTop = workArea.Top;
            var maxTop = workArea.Bottom - 80;

            _panelWindow.Left = Math.Max(minLeft, Math.Min(maxLeft, left));
            _panelWindow.Top = Math.Max(minTop, Math.Min(maxTop, top));
        }

        private void PositionAiAssistantWindow(Window window)
        {
            CenterFloatingWindow(window);
        }

        private void PositionBrandPanelWindow(Window window)
        {
            var workArea = GetCorelHostWorkArea(_dockWindow);
            var preferredLeft = _dockWindow.IsVisible
                ? _dockWindow.Left + (_dockWindow.Width - window.Width) / 2
                : workArea.Left + (workArea.Width - window.Width) / 2;
            var preferredTop = _dockWindow.IsVisible
                ? _dockWindow.Top - window.Height - 12
                : workArea.Top + (workArea.Height - window.Height) / 2 - 48;

            if (preferredTop < workArea.Top + 12)
            {
                preferredTop = _dockWindow.IsVisible
                    ? _dockWindow.Top + _dockWindow.Height + 12
                    : workArea.Top + 12;
            }

            MoveFloatingWindow(window, preferredLeft, preferredTop, 80, _dockWindow);
        }

        private static void MoveFloatingWindow(Window window, double left, double top, double visibleMargin, Window? referenceWindow = null)
        {
            var workArea = GetCorelHostWorkArea(referenceWindow ?? window);
            var minLeft = workArea.Left - window.Width + visibleMargin;
            var maxLeft = workArea.Right - visibleMargin;
            var minTop = workArea.Top;
            var maxTop = workArea.Bottom - visibleMargin;

            window.Left = Math.Max(minLeft, Math.Min(maxLeft, left));
            window.Top = Math.Max(minTop, Math.Min(maxTop, top));
        }

        private void CenterFloatingWindow(Window window)
        {
            var workArea = GetCorelHostWorkArea(_dockWindow);
            MoveFloatingWindow(
                window,
                workArea.Left + (workArea.Width - window.Width) / 2,
                workArea.Top + (workArea.Height - window.Height) / 2,
                80,
                _dockWindow);
        }

        private static Rect GetCorelHostWorkArea(Window? referenceWindow)
        {
            if (TryGetCurrentCorelHostBounds(referenceWindow, out var hostBounds))
            {
                return hostBounds;
            }

            return GetDesktopWorkArea(referenceWindow);
        }

        private Rect GetDockWorkArea()
        {
            return GetDesktopWorkArea(_dockWindow);
        }

        private static bool TryGetCurrentCorelHostBounds(Window? referenceWindow, out Rect bounds)
        {
            bounds = Rect.Empty;
            try
            {
                var owner = Process.GetCurrentProcess().MainWindowHandle;
                if (owner == IntPtr.Zero || !GetWindowRect(owner, out var rect))
                {
                    return false;
                }

                var source = referenceWindow == null ? null : PresentationSource.FromVisual(referenceWindow);
                var transform = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
                var topLeft = transform.Transform(new Point(rect.Left, rect.Top));
                var bottomRight = transform.Transform(new Point(rect.Right, rect.Bottom));
                var candidate = new Rect(topLeft, bottomRight);
                if (candidate.Width <= 0 || candidate.Height <= 0)
                {
                    return false;
                }

                bounds = candidate;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static Rect GetDesktopWorkArea(Window? referenceWindow)
        {
            try
            {
                var handle = referenceWindow == null ? IntPtr.Zero : new WindowInteropHelper(referenceWindow).Handle;
                var screen = handle == IntPtr.Zero
                    ? System.Windows.Forms.Screen.PrimaryScreen
                    : System.Windows.Forms.Screen.FromHandle(handle);
                var area = GetTaskbarAdjustedWorkingArea(screen);
                var source = referenceWindow == null ? null : PresentationSource.FromVisual(referenceWindow);
                var transform = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
                var topLeft = transform.Transform(new Point(area.Left, area.Top));
                var bottomRight = transform.Transform(new Point(area.Right, area.Bottom));
                return new Rect(topLeft, bottomRight);
            }
            catch
            {
                return SystemParameters.WorkArea;
            }
        }

        private static System.Drawing.Rectangle GetTaskbarAdjustedWorkingArea(System.Windows.Forms.Screen screen)
        {
            var area = screen.WorkingArea;
            var bounds = screen.Bounds;
            area = ApplyTaskbarBounds(area, bounds, FindWindow("Shell_TrayWnd", null));

            var taskbar = IntPtr.Zero;
            while (true)
            {
                taskbar = FindWindowEx(IntPtr.Zero, taskbar, "Shell_SecondaryTrayWnd", null);
                if (taskbar == IntPtr.Zero)
                {
                    break;
                }

                area = ApplyTaskbarBounds(area, bounds, taskbar);
            }

            return area;
        }

        private static System.Drawing.Rectangle ApplyTaskbarBounds(
            System.Drawing.Rectangle area,
            System.Drawing.Rectangle screenBounds,
            IntPtr taskbarHandle)
        {
            if (taskbarHandle == IntPtr.Zero || !IsWindowVisible(taskbarHandle))
            {
                return area;
            }

            if (!GetWindowRect(taskbarHandle, out var rect))
            {
                return area;
            }

            var taskbar = System.Drawing.Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            if (!taskbar.IntersectsWith(screenBounds))
            {
                return area;
            }

            var horizontalTaskbar = taskbar.Width >= taskbar.Height;
            if (horizontalTaskbar && taskbar.Top <= screenBounds.Top && taskbar.Bottom > screenBounds.Top)
            {
                area.Y = Math.Max(area.Y, taskbar.Bottom);
                area.Height = Math.Max(0, area.Bottom - area.Y);
            }
            else if (horizontalTaskbar && taskbar.Bottom >= screenBounds.Bottom && taskbar.Top < screenBounds.Bottom)
            {
                area.Height = Math.Max(0, Math.Min(area.Bottom, taskbar.Top) - area.Top);
            }
            else if (!horizontalTaskbar && taskbar.Left <= screenBounds.Left && taskbar.Right > screenBounds.Left)
            {
                area.X = Math.Max(area.X, taskbar.Right);
                area.Width = Math.Max(0, area.Right - area.X);
            }
            else if (!horizontalTaskbar && taskbar.Right >= screenBounds.Right && taskbar.Left < screenBounds.Right)
            {
                area.Width = Math.Max(0, Math.Min(area.Right, taskbar.Left) - area.Left);
            }

            return area;
        }

        private void TryAttachToCorelOwner(Window window)
        {
            try
            {
                var owner = Process.GetCurrentProcess().MainWindowHandle;
                if (owner == IntPtr.Zero)
                {
                    _logger.Warn("Addon split floating owner handle is empty; global topmost is disabled.");
                    return;
                }

                new WindowInteropHelper(window).Owner = owner;
                _logger.Info("Addon split floating window attached to CorelDRAW owner window.");
            }
            catch (Exception ex)
            {
                _logger.Error("Attach addon split floating window to CorelDRAW owner failed.", ex);
            }
        }

        private static void KeepAboveCorel(Window window)
        {
            BringAboveCorel(window);
        }

        private static void BringAboveCorel(Window window)
        {
            if (!window.IsVisible)
            {
                return;
            }

            window.Topmost = false;
            window.Activate();
        }

        private static void ApplyRoundedWindowRegion(Window window, double radius)
        {
            var helper = new WindowInteropHelper(window);
            if (helper.Handle == IntPtr.Zero)
            {
                return;
            }

            var source = PresentationSource.FromVisual(window);
            var scaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1;
            var scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1;
            var width = Math.Max(1, (int)Math.Round(window.ActualWidth * scaleX));
            var height = Math.Max(1, (int)Math.Round(window.ActualHeight * scaleY));
            var radiusX = Math.Max(1, (int)Math.Round(radius * scaleX * 2));
            var radiusY = Math.Max(1, (int)Math.Round(radius * scaleY * 2));
            var region = CreateRoundRectRgn(0, 0, width + 1, height + 1, radiusX, radiusY);
            if (region != IntPtr.Zero)
            {
                SetWindowRgn(helper.Handle, region, true);
            }
        }

        private static void ApplyDwmRoundedCorners(Window window)
        {
            try
            {
                var helper = new WindowInteropHelper(window);
                if (helper.Handle == IntPtr.Zero)
                {
                    return;
                }

                var preference = DwmWindowCornerPreferenceRound;
                DwmSetWindowAttribute(
                    helper.Handle,
                    DwmWindowAttributeWindowCornerPreference,
                    ref preference,
                    sizeof(int));
            }
            catch
            {
            }
        }

        private Vector ScreenPixelsToDipDelta(int x, int y)
        {
            var source = PresentationSource.FromVisual(_dockWindow);
            var transform = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            return transform.Transform(new Vector(x, y));
        }

        private Point ScreenPixelPointToDipPoint(NativePoint point)
        {
            var source = PresentationSource.FromVisual(_dockWindow);
            var transform = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            return transform.Transform(new Point(point.X, point.Y));
        }

        private static bool TryGetCursorPosition(out NativePoint point)
        {
            return GetCursorPos(out point);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(AddonDockPanelHost));
            }
        }

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

        [DllImport("user32.dll")]
        private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool redraw);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out NativePoint point);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr FindWindow(string? className, string? windowName);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr FindWindowEx(IntPtr parentHandle, IntPtr childAfter, string? className, string? windowName);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr windowHandle, out NativeRect rect);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr windowHandle);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr windowHandle, int id, uint modifiers, uint virtualKey);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr windowHandle, int id);

        private const int WindowsMessageHotKey = 0x0312;
        private const uint HotKeyModifierAlt = 0x0001;
        private const uint HotKeyModifierControl = 0x0002;
        private const uint VirtualKeySpace = 0x20;
        private const uint VirtualKeyL = 0x4C;
        private const int DwmWindowAttributeWindowCornerPreference = 33;
        private const int DwmWindowCornerPreferenceRound = 2;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int attributeValue, int attributeSize);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }
    }
}




