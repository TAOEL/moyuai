using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DesignStudio.Cdr2024.Bridge;
using DesignStudio.Cdr2024.Cloud;
using DesignStudio.Cdr2024.Host;
using DesignStudio.Cdr2024.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DesignStudio.Cdr2024.UI
{
    internal sealed class PocControl : UserControl, IDisposable
    {
        private const string VirtualHost = "designstudio.poc";
        private readonly CdrHostAdapter _host;
        private readonly Grid _layout;
        private readonly TextBlock _status;
        private readonly StackPanel _statusPanel;
        private readonly Button _retryButton;
        private readonly Button _shutdownButton;
        private readonly string _hostSessionId = Guid.NewGuid().ToString("N");
        private readonly CloudLicenseService _cloud;
        private WebView2 _webView;
        private BridgeRouter _router;
        private bool _initializing;
        private bool _disposed;

        internal event EventHandler RetryRequested;
        internal event EventHandler ShutdownRequested;

        internal PocControl(CdrHostAdapter host)
        {
            _host = host;
            try
            {
                var cloudBaseUrl = Environment.GetEnvironmentVariable("DESIGNSTUDIO_CLOUD_BASE_URL");
                if (string.IsNullOrWhiteSpace(cloudBaseUrl))
                {
                    cloudBaseUrl = "http://127.0.0.1:3000";
                }
                _cloud = new CloudLicenseService(
                    cloudBaseUrl,
                    CloudLicenseService.DefaultProductId,
                    "0.1.0",
                    deviceName: Environment.MachineName + " / CorelDRAW");
            }
            catch (Exception exception)
            {
                _cloud = null;
                PocLog.Error("cloud.init", "Cloud client initialization failed; all business commands stay denied.", exception);
            }
            _layout = new Grid { Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)) };
            _status = new TextBlock
            {
                Foreground = Brushes.White,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Text = "正在初始化 DESIGN STUDIO…"
            };
            _retryButton = new Button
            {
                Content = "重试 WebView2",
                Margin = new Thickness(0, 12, 0, 0),
                Padding = new Thickness(12, 6, 12, 6),
                HorizontalAlignment = HorizontalAlignment.Left,
                Visibility = Visibility.Collapsed
            };
            _retryButton.Click += OnRetryClick;
            _shutdownButton = new Button
            {
                Content = "关闭",
                Height = 20,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 0, 8, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                BorderThickness = new Thickness(1),
                FontSize = 11
            };
            _shutdownButton.Click += OnShutdownClick;
            _statusPanel = new StackPanel
            {
                MaxWidth = 560,
                Margin = new Thickness(20),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _statusPanel.Children.Add(_status);
            _statusPanel.Children.Add(_retryButton);
            _layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _layout.Children.Add(BuildHeader());
            Grid.SetRow(_statusPanel, 1);
            _layout.Children.Add(_statusPanel);
            Content = _layout;
        }

        private FrameworkElement BuildHeader()
        {
            var header = new Grid
            {
                Height = 34,
                Background = new SolidColorBrush(Color.FromRgb(11, 18, 32))
            };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var title = new TextBlock
            {
                Text = "DESIGN STUDIO · 0.1.0",
                Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(125, 211, 252)),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold
            };
            header.Children.Add(title);
            Grid.SetColumn(title, 0);

            header.Children.Add(_shutdownButton);
            Grid.SetColumn(_shutdownButton, 1);
            return header;
        }

        internal async Task StartAsync()
        {
            if (_disposed || _initializing || _webView != null)
            {
                return;
            }

            _initializing = true;
            _statusPanel.Visibility = Visibility.Visible;
            _retryButton.Visibility = Visibility.Collapsed;
            _status.Text = "正在初始化 WebView2…";
            try
            {
                var userDataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DesignStudio", "Cdr2024Poc", "WebView2");
                Directory.CreateDirectory(userDataFolder);
                var environment = await CoreWebView2Environment.CreateAsync(null, userDataFolder);

                _webView = new WebView2();
                Grid.SetRow(_webView, 1);
                _layout.Children.Add(_webView);
                await _webView.EnsureCoreWebView2Async(environment);
                ConfigureWebView();
                // 冒烟环境没有稳定鼠标落点，改用注入式自测：仅当同目录存在 selftest.flag 时，
                // 给本地 UI 追加 ?selftest=1，由页面自己直接调 Bridge 完成用例；删掉标记即恢复默认行为。
                var selftestQuery = string.Empty;
                try
                {
                    var markerPath = Path.Combine(
                        Path.GetDirectoryName(typeof(PocControl).Assembly.Location),
                        "selftest.flag");
                    if (File.Exists(markerPath))
                    {
                        selftestQuery = "?selftest=1";
                        PocLog.Info("webview.lifecycle", "Self-test mode enabled by selftest.flag.");
                    }
                }
                catch (Exception markerException)
                {
                    PocLog.Error("webview.lifecycle", "Failed to check selftest.flag; default UI will be used.", markerException);
                }

                var devMode = selftestQuery.Length > 0;
                _router = new BridgeRouter(
                    _host,
                    _hostSessionId,
                    PostMessage,
                    CapabilityTable.Cdr2024(devMode),
                    _cloud,
                    devMode);

                _webView.CoreWebView2.Navigate("https://" + VirtualHost + "/index.html" + selftestQuery);
                PocLog.Info("webview.lifecycle", "WebView2 initialized and navigation started.");
            }
            catch (Exception exception)
            {
                PocLog.Error("webview.lifecycle", "WebView2 initialization failed.", exception);
                _status.Text = "WebView2 初始化失败：\n" + exception.Message + "\n\n日志：" + PocLog.LogPath;
                _statusPanel.Visibility = Visibility.Visible;
                _retryButton.Visibility = Visibility.Visible;
                DisposeWebView();
            }
            finally
            {
                _initializing = false;
            }
        }

        internal void Shutdown()
        {
            if (_router != null)
            {
                _router.Dispose();
                _router = null;
            }
            DisposeWebView();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            Shutdown();
            _disposed = true;
        }

        private void ConfigureWebView()
        {
            var core = _webView.CoreWebView2;
            var uiPath = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "UI");
            if (!Directory.Exists(uiPath))
            {
                throw new DirectoryNotFoundException("找不到本地 UI 目录：" + uiPath);
            }

            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDefaultScriptDialogsEnabled = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;
            core.SetVirtualHostNameToFolderMapping(VirtualHost, uiPath, CoreWebView2HostResourceAccessKind.DenyCors);
            core.WebMessageReceived += OnWebMessageReceived;
            core.NavigationStarting += OnNavigationStarting;
            core.NavigationCompleted += OnNavigationCompleted;
            core.NewWindowRequested += OnNewWindowRequested;
            core.PermissionRequested += OnPermissionRequested;
            core.WebResourceRequested += OnWebResourceRequested;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            PocLog.Info("webview.security", "WebView2 security baseline applied: devtools=off, permissions=deny, resources=local-only.");
        }

        private async void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (!Dispatcher.CheckAccess())
            {
                _ = Dispatcher.BeginInvoke(new Action<object, CoreWebView2WebMessageReceivedEventArgs>(OnWebMessageReceived), sender, e);
                return;
            }
            var router = _router;
            if (!IsLocalSource(e.Source) || router == null)
            {
                PocLog.Info("bridge.security", "Rejected message from non-local source: " + e.Source);
                return;
            }

            try
            {
                var response = await router.HandleMessageAsync(e.WebMessageAsJson);
                await Dispatcher.InvokeAsync(() => PostMessage(response));
            }
            catch (Exception exception)
            {
                PocLog.Error("bridge.request", "WebMessage dispatch failed.", exception);
            }
        }

        private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!IsLocalSource(e.Uri))
            {
                e.Cancel = true;
                PocLog.Info("webview.security", "Blocked navigation: " + e.Uri);
            }
        }

        private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.IsSuccess)
            {
                _statusPanel.Visibility = Visibility.Collapsed;
                _retryButton.Visibility = Visibility.Collapsed;
                PocLog.Info("webview.lifecycle", "Local UI navigation completed.");
            }
            else
            {
                _status.Text = "本地 UI 加载失败，WebErrorStatus=" + e.WebErrorStatus;
                _statusPanel.Visibility = Visibility.Visible;
                _retryButton.Visibility = Visibility.Visible;
                PocLog.Error("webview.lifecycle", "Local UI navigation failed.", new InvalidOperationException(e.WebErrorStatus.ToString()));
            }
        }

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
        }

        private void OnPermissionRequested(object sender, CoreWebView2PermissionRequestedEventArgs e)
        {
            e.State = CoreWebView2PermissionState.Deny;
            PocLog.Info("webview.security", "Permission denied: " + e.PermissionKind + " from " + e.Uri);
        }

        private void OnWebResourceRequested(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            if (IsAllowedResource(e.Request.Uri))
            {
                return;
            }

            var core = _webView == null ? null : _webView.CoreWebView2;
            if (core == null)
            {
                return;
            }
            e.Response = core.Environment.CreateWebResourceResponse(
                null,
                403,
                "Forbidden",
                "Content-Type: text/plain; charset=utf-8");
            PocLog.Info("webview.security", "Blocked external resource: " + e.Request.Uri);
        }

        private void PostMessage(string json)
        {
            if (_disposed || _webView == null || _webView.CoreWebView2 == null)
            {
                return;
            }
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action<string>(PostMessage), json);
                return;
            }
            _webView.CoreWebView2.PostWebMessageAsJson(json);
        }

        private static bool IsLocalSource(string value)
        {
            Uri uri;
            return Uri.TryCreate(value, UriKind.Absolute, out uri) &&
                string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(uri.Host, VirtualHost, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAllowedResource(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            Uri uri;
            if (!Uri.TryCreate(value, UriKind.Absolute, out uri))
            {
                return false;
            }

            if (string.Equals(uri.Scheme, "about", StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(uri.OriginalString, "about:blank", StringComparison.OrdinalIgnoreCase);
            }

            if (string.Equals(uri.Scheme, "data", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.Equals(uri.Scheme, "blob", StringComparison.OrdinalIgnoreCase))
            {
                return string.Equals(uri.Host, VirtualHost, StringComparison.OrdinalIgnoreCase);
            }

            return IsLocalSource(value);
        }

        private void OnShutdownClick(object sender, RoutedEventArgs e)
        {
            if (_disposed || _initializing)
            {
                return;
            }
            var handler = ShutdownRequested;
            if (handler == null)
            {
                PocLog.Error(
                    "docker.lifecycle",
                    "Shutdown requested but no host handler is attached.",
                    new InvalidOperationException("ShutdownRequested has no subscriber."));
                return;
            }
            handler(this, EventArgs.Empty);
        }

        private void OnRetryClick(object sender, RoutedEventArgs e)
        {
            if (_disposed || _initializing)
            {
                return;
            }
            var handler = RetryRequested;
            if (handler == null)
            {
                PocLog.Error(
                    "webview.lifecycle",
                    "Retry requested but no host handler is attached.",
                    new InvalidOperationException("RetryRequested has no subscriber."));
                return;
            }
            handler(this, EventArgs.Empty);
        }

        private void DisposeWebView()
        {
            if (_webView == null)
            {
                return;
            }
            try
            {
                _layout.Children.Remove(_webView);
                _webView.Dispose();
            }
            catch (Exception exception)
            {
                PocLog.Error("webview.lifecycle", "WebView2 disposal failed.", exception);
            }
            _webView = null;
        }
    }
}
