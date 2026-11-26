using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Moyu.Cdr.Bridge.DTO;
using Moyu.Cdr.Bridge.Events;
using Moyu.Cdr.Bridge.Serialization;
using Moyu.Cdr.Infrastructure.Logging;

namespace Moyu.Cdr.Host.WebView
{
    public sealed class WebView2Manager : IDisposable
    {
        private const int InitializationTimeoutMs = 12000;
        private readonly BridgeJsonSerializer _serializer;
        private readonly EventBus _eventBus;
        private readonly ILogger _logger;
        private WebView2? _webView;
        private bool _initialized;
        private bool _initializing;
        private CoreWebView2? _navigationDiagnosticsTarget;
        private EventHandler<CoreWebView2NavigationCompletedEventArgs>? _navigationCompletedHandler;
        private string _pendingRoute = "/";
        private string? _pendingPanelKey;
        private string _hostTheme = "dark";
        private int _navigationVersion;
        private int _browserGeneration;
        private bool _initializationRequested;
        private bool _disposed;

        public WebView2Manager(BridgeJsonSerializer serializer, EventBus eventBus, ILogger logger)
        {
            _serializer = serializer;
            _eventBus = eventBus;
            _logger = logger;
            _eventBus.EventPublished += OnEventPublished;
        }

        public event EventHandler<string>? MessageReceived;
        public event EventHandler? BrowserFailed;
        public event EventHandler? NavigationCompleted;

        public bool IsInitialized => _initialized;
        public bool HasLiveBrowser => TryHasLiveBrowser();
        public int CreateCount { get; private set; }
        public int AttachCallCount { get; private set; }
        public int BrowserGeneration => _browserGeneration;
        public string HostTheme => _hostTheme;

        public WebView2 AttachOrCreate()
        {
            AttachCallCount++;
            if (_webView != null)
            {
                return _webView;
            }

            _webView = new WebView2
            {
                CreationProperties = new CoreWebView2CreationProperties
                {
                    UserDataFolder = Path.Combine(
                        System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                        "Moyu.Cdr",
                        "WebView2")
                },
                DefaultBackgroundColor = System.Drawing.Color.Transparent
            };
            _browserGeneration++;
            CreateCount++;
            _webView.WebMessageReceived += OnWebMessageReceived;
            return _webView;
        }

        public async Task EnsureInitializedAsync(CancellationToken token)
        {
            if (_disposed || _initialized || _webView == null || _initializing)
            {
                return;
            }

            var webView = _webView;
            var generation = _browserGeneration;
            if (!webView.Dispatcher.CheckAccess())
            {
                await webView.Dispatcher.InvokeAsync(() => EnsureInitializedAsync(token)).Task.Unwrap().ConfigureAwait(false);
                return;
            }

            try
            {
                _initializing = true;
                await EnsureCoreWebView2WithTimeoutAsync(webView, generation, token).ConfigureAwait(true);
                if (!IsCurrentBrowser(webView, generation))
                {
                    _logger.Warn("Discarded stale WebView2 initialization result.");
                    return;
                }

                token.ThrowIfCancellationRequested();
                webView.CoreWebView2.ProcessFailed += OnProcessFailed;
                AttachNavigationDiagnostics(webView.CoreWebView2);
                NavigateToWebUi();
                _initialized = true;
            }
            catch (TimeoutException ex)
            {
                _logger.Error("WebView2 initialization timed out.", ex);
                if (IsCurrentBrowser(webView, generation))
                {
                    ResetBrowserForRecovery("WebView2 initialization timeout");
                    BrowserFailed?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (Exception ex)
            {
                _logger.Error("WebView2 initialization failed.", ex);
                if (IsCurrentBrowser(webView, generation))
                {
                    ResetBrowserForRecovery("WebView2 initialization failed");
                    BrowserFailed?.Invoke(this, EventArgs.Empty);
                }
            }
            finally
            {
                if (IsCurrentBrowser(webView, generation))
                {
                    _initializing = false;
                }
            }
        }

        public void PostResponse(ResponseDto response)
        {
            PostJson(_serializer.SerializeResponse(response));
        }

        public void NavigateToRoute(string route)
        {
            _pendingRoute = NormalizeRoute(route);
            _pendingPanelKey = null;
            NavigateToWebUiUri(BuildWebUiUri(_pendingRoute, theme: _hostTheme));
        }

        public void SetHostTheme(string? theme)
        {
            _hostTheme = NormalizeTheme(theme ?? "dark");
        }

        public void ResetBrowserForRecovery(string reason)
        {
            if (_disposed)
            {
                return;
            }

            var webView = _webView;
            if (webView != null && !webView.Dispatcher.CheckAccess())
            {
                webView.Dispatcher.BeginInvoke(new Action(() => ResetBrowserForRecovery(reason)));
                return;
            }

            _logger.Warn("Resetting WebView2 browser instance: " + reason);
            DisposeWebViewControl();
        }

        public void NavigateToHostPanel(string panelKey, bool toggleTheme = false)
        {
            var safePanel = NormalizePanelKey(panelKey);
            _pendingRoute = "/";
            _pendingPanelKey = safePanel;
            if (toggleTheme)
            {
                _hostTheme = ToggleTheme(_hostTheme);
                PostHostThemeChanged();
            }

            var uri = BuildWebUiUri("/", safePanel, _hostTheme, NextNavigationVersion());
            _logger.Info("Navigating WebView2 host panel: " + safePanel);
            NavigateToWebUiUri(uri);
        }

        public void RefreshHostPanel(string panelKey)
        {
            NavigateToHostPanel(panelKey);
        }

        private void NavigateToWebUiUri(string uri)
        {
            if (_disposed)
            {
                return;
            }

            var webView = _webView;
            if (webView == null)
            {
                return;
            }

            if (!webView.Dispatcher.CheckAccess())
            {
                webView.Dispatcher.BeginInvoke(new Action(() => NavigateToWebUiUri(uri)));
                return;
            }

            if (webView.CoreWebView2 == null)
            {
                _logger.Info("WebView2 navigation queued until initialization completes.");
                EnsureInitializationRequested();
                return;
            }

            _logger.Info("Navigating WebView2 uri: " + uri);
            webView.CoreWebView2.Navigate(uri);
        }

        private void EnsureInitializationRequested()
        {
            if (_disposed || _initialized || _initializationRequested || _webView == null)
            {
                return;
            }

            _initializationRequested = true;
            _ = InitializeFromQueuedNavigationAsync();
        }

        private async Task InitializeFromQueuedNavigationAsync()
        {
            try
            {
                await EnsureInitializedAsync(CancellationToken.None).ConfigureAwait(true);
            }
            finally
            {
                _initializationRequested = false;
            }
        }

        public void Dispose()
        {
            _disposed = true;
            _eventBus.EventPublished -= OnEventPublished;
            DisposeWebViewControl();
        }

        private void DisposeWebViewControl()
        {
            if (_webView != null)
            {
                _webView.WebMessageReceived -= OnWebMessageReceived;
                if (_webView.CoreWebView2 != null)
                {
                    _webView.CoreWebView2.ProcessFailed -= OnProcessFailed;
                }

                DetachNavigationDiagnostics();
                _webView.Dispose();
                _webView = null;
            }

            _browserGeneration++;
            _initialized = false;
            _initializationRequested = false;
            _initializing = false;
        }

        private async Task EnsureCoreWebView2WithTimeoutAsync(WebView2 webView, int generation, CancellationToken token)
        {
            var initialization = webView.EnsureCoreWebView2Async();
            var timeout = Task.Delay(TimeSpan.FromMilliseconds(InitializationTimeoutMs), token);
            var completed = await Task.WhenAny(initialization, timeout).ConfigureAwait(true);
            if (completed == initialization)
            {
                await initialization.ConfigureAwait(true);
                return;
            }

            token.ThrowIfCancellationRequested();
            if (!IsCurrentBrowser(webView, generation))
            {
                return;
            }

            _ = initialization.ContinueWith(
                task =>
                {
                    if (task.Exception != null)
                    {
                        _logger.Error("Late WebView2 initialization failed after timeout.", task.Exception);
                    }
                },
                TaskContinuationOptions.OnlyOnFaulted);
            throw new TimeoutException("WebView2 initialization exceeded " + InitializationTimeoutMs.ToString(System.Globalization.CultureInfo.InvariantCulture) + " ms.");
        }

        private bool IsCurrentBrowser(WebView2 webView, int generation)
        {
            return !_disposed && ReferenceEquals(_webView, webView) && _browserGeneration == generation;
        }

        private bool TryHasLiveBrowser()
        {
            try
            {
                return !_disposed && _webView != null && _initialized && _webView.CoreWebView2 != null;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
            catch (COMException)
            {
                return false;
            }
        }

        private void NavigateToWebUi()
        {
            var index = FindWebUiIndex();

            if (File.Exists(index))
            {
                var webUiRoot = Path.GetDirectoryName(index) ?? AppDomain.CurrentDomain.BaseDirectory;
                const string hostName = "moyu.local";
                _logger.Info("Mapping WebView2 virtual host to WebUI: " + webUiRoot);
                _webView!.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    hostName,
                    webUiRoot,
                    CoreWebView2HostResourceAccessKind.Allow);
                _logger.Info("Navigating WebView2 to WebUI virtual host route: " + _pendingRoute);
                _webView.CoreWebView2.Navigate(BuildWebUiUri(_pendingRoute, _pendingPanelKey, _hostTheme));
            }
            else
            {
                _logger.Warn("WebUI build output not found: " + index);
                _webView!.NavigateToString("<html><body><h1>Moyu.Cdr</h1><p>WebUI build output not found.</p></body></html>");
            }
        }

        private static string FindWebUiIndex()
        {
            var assemblyDirectory = Path.GetDirectoryName(typeof(WebView2Manager).Assembly.Location) ?? AppDomain.CurrentDomain.BaseDirectory;
            var candidates = new[]
            {
                Path.Combine(assemblyDirectory, "WebUI", "index.html"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WebUI", "index.html"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "WebUI", "index.html"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", "..", "..", "WebUI", "index.html"),
            };

            foreach (var candidate in candidates)
            {
                var fullPath = Path.GetFullPath(candidate);
                if (File.Exists(fullPath))
                {
                    return fullPath;
                }
            }

            return Path.GetFullPath(candidates[0]);
        }

        private static string BuildWebUiUri(string route, string? panelKey = null, string? theme = null, int? navigationVersion = null)
        {
            var query = "?host=corel";
            if (!string.IsNullOrWhiteSpace(panelKey))
            {
                query += "&panel=" + NormalizePanelKey(panelKey);
            }

            if (!string.IsNullOrWhiteSpace(theme))
            {
                query += "&theme=" + NormalizeTheme(theme ?? "dark");
            }

            if (navigationVersion.HasValue)
            {
                query += "&nav=" + navigationVersion.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            return "https://moyu.local/index.html" + query + "#" + NormalizeRoute(route);
        }

        private int NextNavigationVersion()
        {
            _navigationVersion++;
            if (_navigationVersion == int.MaxValue)
            {
                _navigationVersion = 1;
            }

            return _navigationVersion;
        }

        private static string ToggleTheme(string theme)
        {
            return string.Equals(theme, "dark", StringComparison.OrdinalIgnoreCase) ? "light" : "dark";
        }

        private static string NormalizeTheme(string theme)
        {
            return string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase) ? "light" : "dark";
        }

        private void PostHostThemeChanged()
        {
            PostJson("{\"event\":\"ui.themeChanged\",\"timestamp\":" +
                DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture) +
                ",\"payload\":{\"theme\":\"" + _hostTheme + "\"}}");
        }

        private static string NormalizeRoute(string route)
        {
            if (string.IsNullOrWhiteSpace(route))
            {
                return "/";
            }

            route = route.Trim();
            if (route.StartsWith("#", StringComparison.Ordinal))
            {
                route = route.Substring(1);
            }

            return route.StartsWith("/", StringComparison.Ordinal) ? route : "/" + route;
        }

        private static string NormalizePanelKey(string? panelKey)
        {
            if (string.Equals(panelKey, "my", StringComparison.OrdinalIgnoreCase))
            {
                return "my";
            }

            if (string.Equals(panelKey, "ai", StringComparison.OrdinalIgnoreCase))
            {
                return "ai";
            }

            return "tools";
        }

        private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            MessageReceived?.Invoke(this, e.WebMessageAsJson);
        }

        private void OnEventPublished(object? sender, EventDto e)
        {
            PostJson(_serializer.SerializeEvent(e));
        }

        private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
        {
            _logger.Error("WebView2 process failed: " + e.ProcessFailedKind);
            ResetBrowserForRecovery("WebView2 process failed: " + e.ProcessFailedKind);
            BrowserFailed?.Invoke(this, EventArgs.Empty);
        }

        private void AttachNavigationDiagnostics(CoreWebView2 coreWebView2)
        {
            if (ReferenceEquals(_navigationDiagnosticsTarget, coreWebView2) && _navigationCompletedHandler != null)
            {
                return;
            }

            DetachNavigationDiagnostics();
            _navigationCompletedHandler = (sender, args) =>
            {
                if (args.IsSuccess)
                {
                    _logger.Info("WebView2 navigation completed.");
                    NavigationCompleted?.Invoke(this, EventArgs.Empty);
                }
                else if (args.WebErrorStatus == CoreWebView2WebErrorStatus.ConnectionAborted)
                {
                    _logger.Warn("WebView2 navigation was superseded by a newer navigation; ignoring ConnectionAborted.");
                }
                else
                {
                    _logger.Error("WebView2 navigation failed: " + args.WebErrorStatus);
                    ResetBrowserForRecovery("WebView2 navigation failed: " + args.WebErrorStatus);
                    BrowserFailed?.Invoke(this, EventArgs.Empty);
                }
            };
            _navigationDiagnosticsTarget = coreWebView2;
            coreWebView2.NavigationCompleted += _navigationCompletedHandler;
        }

        private void DetachNavigationDiagnostics()
        {
            if (_navigationDiagnosticsTarget != null && _navigationCompletedHandler != null)
            {
                try
                {
                    _navigationDiagnosticsTarget.NavigationCompleted -= _navigationCompletedHandler;
                }
                catch (COMException ex)
                {
                    _logger.Warn("Detach WebView2 navigation diagnostics skipped: " + ex.Message);
                }
                catch (InvalidOperationException ex)
                {
                    _logger.Warn("Detach WebView2 navigation diagnostics skipped: " + ex.Message);
                }
            }

            _navigationDiagnosticsTarget = null;
            _navigationCompletedHandler = null;
        }

        private void PostJson(string json)
        {
            var webView = _webView;
            if (webView == null)
            {
                return;
            }

            try
            {
                if (!webView.Dispatcher.CheckAccess())
                {
                    webView.Dispatcher.BeginInvoke(new Action(() => PostJson(json)));
                    return;
                }

                if (webView.CoreWebView2 == null)
                {
                    return;
                }

                webView.CoreWebView2.PostWebMessageAsJson(json);
            }
            catch (ObjectDisposedException ex)
            {
                _logger.Error("Post web message skipped because WebView2 is disposed.", ex);
            }
            catch (COMException ex)
            {
                _logger.Error("Post web message skipped because WebView2 COM object is not available.", ex);
            }
            catch (InvalidOperationException ex)
            {
                _logger.Error("Post web message skipped because WebView2 is not available.", ex);
            }
        }
    }
}
