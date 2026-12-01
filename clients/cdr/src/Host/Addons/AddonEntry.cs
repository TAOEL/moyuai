using Moyu.Cdr.Host.Lifecycle;
using Moyu.Cdr.Host.Environment;
using Moyu.Cdr.Infrastructure.Logging;
using Moyu.Cdr.Shared;
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Moyu.Cdr.Host.Addons
{
    public sealed class AddonEntry : UserControl, IDisposable
    {
        private static readonly object LifecycleSync = new object();
        private static readonly ILogger Logger = new FileLogger();
        private static PluginLifecycleManager? s_lifecycleManager;
        private static bool s_lifecycleStarted;
        private static bool s_shutdownHooksRegistered;
        private static ResolveEventHandler? s_dependencyResolver;
        private static Timer? s_hostMainWindowWatchdogTimer;
        private static bool s_hostMainWindowSeen;
        private static int s_hostMainWindowLostTicks;
        private static bool s_hostMainWindowLostStopRequested;
        private const int HostMainWindowLostTickThreshold = 2;

        private bool _started;
        private bool _disposed;

        public AddonEntry()
        {
            MinHeight = 30;
            MaxHeight = 30;
            Height = 30;
            MinWidth = 34;
            MaxWidth = 40;
            Width = 38;
            Background = Brushes.Transparent;
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_started)
            {
                return;
            }

            _started = true;
            WriteAddonMarker("loaded");
            Content = CreateIconEntry();
            if (IsLifecycleExplicitlyEnabled())
            {
                StartLifecycleCore();
            }
            else
            {
                WriteAddonMarker("safe-shell");
            }
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            WriteAddonMarker("unloaded");
            StopLifecycleCore("entry-unloaded");
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Loaded -= OnLoaded;
            Unloaded -= OnUnloaded;
            WriteAddonMarker("disposed");
            StopLifecycleCore("entry-disposed");
        }

        private static bool IsLifecycleExplicitlyEnabled()
        {
            return string.Equals(
                System.Environment.GetEnvironmentVariable("MOYU_ENABLE_ADDON_LIFECYCLE"),
                "1",
                StringComparison.Ordinal);
        }

        private UIElement CreateIconEntry()
        {
            var button = new Button
            {
                Width = 32,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(2, 2, 2, 2),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ToolTip = "打开 Moyu.Cdr 悬浮 Dock",
                Cursor = System.Windows.Input.Cursors.Hand,
                Content = CreateMoyuIcon()
            };
            button.Click += OnEntryButtonClick;
            return button;
        }

        private static UIElement CreateMoyuIcon()
        {
            var group = new Grid
            {
                Width = 24,
                Height = 24
            };

            group.Children.Add(new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(6),
                Background = new SolidColorBrush(Color.FromRgb(22, 25, 30)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(139, 216, 45)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });

            group.Children.Add(new TextBlock
            {
                Text = "企",
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(139, 216, 45)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });

            return group;
        }

        private void OnEntryButtonClick(object sender, RoutedEventArgs e)
        {
            if (_disposed)
            {
                return;
            }

            StartLifecycleCore();
        }

        public static void ShowFromExternal(string route = "/")
        {
            StartLifecycleCore(route, null);
        }

        public static void ShowFromExternal(string route, object? corelApplication)
        {
            StartLifecycleCore(route, corelApplication);
        }

        // Shell 只能把“启动成功”当作生命周期 Ready 且 Dock 面板真实可见；
        // ShowFromExternal 返回不代表成功，因为 Start 会吞异常并转 Faulted。
        public static bool IsReadyForStartupConfirmation()
        {
            lock (LifecycleSync)
            {
                if (!s_lifecycleStarted || s_lifecycleManager == null) return false;
                var snapshot = s_lifecycleManager.GetStabilitySnapshot();
                return snapshot.State == PluginState.Ready &&
                    snapshot.HasDockPanel &&
                    snapshot.IsPanelVisible;
            }
        }

        public static string GetStartupSnapshotText()
        {
            lock (LifecycleSync)
            {
                if (!s_lifecycleStarted || s_lifecycleManager == null) return "lifecycle-not-started";
                var snapshot = s_lifecycleManager.GetStabilitySnapshot();
                return "State=" + snapshot.State
                    + ";HasDockPanel=" + snapshot.HasDockPanel
                    + ";IsPanelVisible=" + snapshot.IsPanelVisible
                    + ";Host=" + snapshot.ActiveDockPanelHostType;
            }
        }

        private static void StartLifecycleCore(string route = "/", object? corelApplication = null)
        {
            WriteAddonMarker("show-request:" + route);

            try
            {
                EnsureShutdownHooksRegistered();
                lock (LifecycleSync)
                {
                    if (corelApplication != null)
                    {
                        CorelHostApplicationProvider.Set(corelApplication);
                    }

                    if (!s_lifecycleStarted || s_lifecycleManager == null)
                    {
                        WriteAddonMarker("lifecycle-starting");
                        var lifecycleManager = new PluginLifecycleManager(
                            new AddonDockPanelHostFactory(),
                            null,
                            ResolveStartupCorelApplication);
                        var startupApplication = corelApplication ?? CorelHostApplicationProvider.Current;
                        WriteAddonMarker(startupApplication == null ? "lifecycle-host-missing" : "lifecycle-host-injected");
                        lifecycleManager.Start(startupApplication);
                        CorelHostApplicationProvider.Clear(startupApplication);
                        s_lifecycleManager = lifecycleManager;
                        s_lifecycleStarted = true;
                        StartHostMainWindowWatchdog();
                        WriteAddonMarker("lifecycle-started");
                    }

                    s_lifecycleManager.ShowPanel(route);
                    WriteAddonMarker("show-panel-called:" + route);
                    WriteStabilitySnapshotMarker(s_lifecycleManager);
                    ScheduleDelayedStabilitySnapshot(s_lifecycleManager);
                }
            }
            catch (Exception ex)
            {
                WriteAddonMarker("show-panel-error:" + ex.GetType().FullName + ":" + ex.Message);
                lock (LifecycleSync)
                {
                    try
                    {
                        s_lifecycleManager?.Dispose();
                    }
                    catch
                    {
                    }

                    StopHostMainWindowWatchdog();
                    s_lifecycleManager = null;
                    s_lifecycleStarted = false;
                    CorelHostApplicationProvider.Clear();
                }
            }
        }

        private static void StopLifecycleCore(string reason)
        {
            lock (LifecycleSync)
            {
                if (s_lifecycleManager == null)
                {
                    s_lifecycleStarted = false;
                    return;
                }

                WriteAddonMarker("lifecycle-stopping:" + reason);
                try
                {
                    s_lifecycleManager.Dispose();
                }
                catch (Exception ex)
                {
                    WriteAddonMarker("lifecycle-stop-error:" + ex.GetType().FullName + ":" + ex.Message);
                }
                finally
                {
                    StopHostMainWindowWatchdog();
                    s_lifecycleManager = null;
                    s_lifecycleStarted = false;
                    CorelHostApplicationProvider.Clear();
                    WriteAddonMarker("lifecycle-stopped:" + reason);
                }
            }
        }

        private static void EnsureShutdownHooksRegistered()
        {
            lock (LifecycleSync)
            {
                if (s_shutdownHooksRegistered)
                {
                    return;
                }

                AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
                EnsureAddonDependencyResolver();
                if (Application.Current != null)
                {
                    Application.Current.Exit += OnApplicationExit;
                }

                s_shutdownHooksRegistered = true;
                WriteAddonMarker("shutdown-hooks-registered");
            }
        }

        // CorelDRAW 的进程基目录是 Programs64，插件 DLL 全在 Addons\Moyu.Cdr，
        // 默认探测路径找不到它们，XAML 里写 ui: 命名空间会直接抛"找不到 Wpf.Ui"。
        // 这里只按"同名 DLL 必须真实存在于插件目录"来放行，不改变既有安全边界。
        private static void EnsureAddonDependencyResolver()
        {
            if (s_dependencyResolver != null)
            {
                return;
            }

            var hostDirectory = System.IO.Path.GetDirectoryName(typeof(AddonEntry).Assembly.Location);
            if (string.IsNullOrEmpty(hostDirectory))
            {
                WriteAddonMarker("dependency-resolver-skipped:no-host-dir");
                return;
            }

            s_dependencyResolver = (sender, args) =>
            {
                try
                {
                    var simpleName = new AssemblyName(args.Name).Name;
                    if (string.IsNullOrEmpty(simpleName))
                    {
                        return null;
                    }

                    var candidate = System.IO.Path.Combine(hostDirectory, simpleName + ".dll");
                    return System.IO.File.Exists(candidate) ? Assembly.LoadFrom(candidate) : null;
                }
                catch
                {
                    // 解析失败交给运行时继续报原始错误，不要在这里吞成别的异常。
                    return null;
                }
            };
            AppDomain.CurrentDomain.AssemblyResolve += s_dependencyResolver;
            WriteAddonMarker("dependency-resolver-registered");
        }

        private static void StartHostMainWindowWatchdog()
        {
            if (s_hostMainWindowWatchdogTimer != null)
            {
                return;
            }

            s_hostMainWindowSeen = Process.GetCurrentProcess().MainWindowHandle != IntPtr.Zero;
            s_hostMainWindowLostTicks = 0;
            s_hostMainWindowLostStopRequested = false;
            s_hostMainWindowWatchdogTimer = new Timer(
                OnHostMainWindowWatchdogTick,
                null,
                TimeSpan.FromSeconds(1),
                TimeSpan.FromSeconds(1));
            WriteAddonMarker("host-main-window-watchdog-started");
        }

        private static void StopHostMainWindowWatchdog()
        {
            s_hostMainWindowWatchdogTimer?.Dispose();
            s_hostMainWindowWatchdogTimer = null;
            s_hostMainWindowSeen = false;
            s_hostMainWindowLostTicks = 0;
            s_hostMainWindowLostStopRequested = false;
        }

        private static void OnHostMainWindowWatchdogTick(object? state)
        {
            try
            {
                var shouldStopLifecycle = false;
                lock (LifecycleSync)
                {
                    if (!s_lifecycleStarted || s_lifecycleManager == null)
                    {
                        return;
                    }

                    var owner = Process.GetCurrentProcess().MainWindowHandle;
                    if (owner != IntPtr.Zero)
                    {
                        s_hostMainWindowSeen = true;
                        s_hostMainWindowLostTicks = 0;
                        return;
                    }

                    if (!s_hostMainWindowSeen || s_hostMainWindowLostStopRequested)
                    {
                        return;
                    }

                    s_hostMainWindowLostTicks++;
                    if (s_hostMainWindowLostTicks >= HostMainWindowLostTickThreshold)
                    {
                        s_hostMainWindowLostStopRequested = true;
                        shouldStopLifecycle = true;
                    }
                }

                if (shouldStopLifecycle)
                {
                    WriteAddonMarker("host-main-window-lost");
                    StopLifecycleCore("host-main-window-lost");
                }
            }
            catch (Exception ex)
            {
                WriteAddonMarker("host-main-window-watchdog-error:" + ex.GetType().FullName + ":" + ex.Message);
            }
        }

        private static void OnProcessExit(object? sender, EventArgs e)
        {
            StopLifecycleCore("process-exit");
        }

        private static void OnApplicationExit(object sender, ExitEventArgs e)
        {
            StopLifecycleCore("application-exit");
        }

        private static void WriteAddonMarker(string state)
        {
            if (!ShouldWriteAddonMarker(state))
            {
                return;
            }

            try
            {
                var root = Path.Combine(
                    System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
                    "Moyu.Cdr",
                    "Logs");
                Directory.CreateDirectory(root);
                var path = Path.Combine(root, "coreldraw-addon-entry.log");
                File.AppendAllText(path, DateTimeOffset.Now.ToString("O") + " " + state + System.Environment.NewLine);
            }
            catch
            {
            }
        }

        private static bool ShouldWriteAddonMarker(string state)
        {
            if (string.Equals(
                System.Environment.GetEnvironmentVariable("MOYU_ADDON_ENTRY_LOG"),
                "1",
                StringComparison.Ordinal))
            {
                return true;
            }

            return state.StartsWith("show-", StringComparison.Ordinal) ||
                state.StartsWith("host-", StringComparison.Ordinal) ||
                state.StartsWith("lifecycle-", StringComparison.Ordinal);
        }

        private static void WriteStabilitySnapshotMarker(PluginLifecycleManager lifecycleManager)
        {
            try
            {
                var snapshot = lifecycleManager.GetStabilitySnapshot();
                WriteAddonMarker(
                    "show-stability:"
                    + "State=" + snapshot.State
                    + ";ConfiguredDockHostMode=" + snapshot.ConfiguredDockHostMode
                    + ";ActiveDockPanelHostType=" + snapshot.ActiveDockPanelHostType
                    + ";ActiveDockPanelHostKind=" + snapshot.ActiveDockPanelHostKind
                    + ";ActiveDockerAdapterType=" + snapshot.ActiveDockerAdapterType
                    + ";IsDockerAdapterAttached=" + snapshot.IsDockerAdapterAttached
                    + ";HasDockPanel=" + snapshot.HasDockPanel
                    + ";IsPanelVisible=" + snapshot.IsPanelVisible
                    + ";HasWebViewManager=" + snapshot.HasWebViewManager
                    + ";IsWebViewInitialized=" + snapshot.IsWebViewInitialized
                    + ";WebViewCreateCount=" + snapshot.WebViewCreateCount
                    + ";WebViewAttachCallCount=" + snapshot.WebViewAttachCallCount
                    + ";DockHostFallbackCount=" + snapshot.DockHostFallbackCount
                    + ";BrowserRecoveryCount=" + snapshot.BrowserRecoveryCount);
            }
            catch
            {
            }
        }

        private static void ScheduleDelayedStabilitySnapshot(PluginLifecycleManager lifecycleManager)
        {
            Task.Delay(1500).ContinueWith(_ =>
            {
                lock (LifecycleSync)
                {
                    if (ReferenceEquals(s_lifecycleManager, lifecycleManager))
                    {
                        WriteStabilitySnapshotMarker(lifecycleManager);
                    }
                }
            });
        }

        private static object? ResolveStartupCorelApplication(ILogger logger)
        {
            return CorelHostApplicationProvider.Current;
        }
    }
}
