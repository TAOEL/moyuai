using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.AddonShell.Addons
{
    public sealed class AddonEntry : UserControl, IDisposable
    {
        private const int StartupReadyTimeoutSeconds = 20;

        // T4-09/A：本次交付没有代码签名证书，服务端 stable/beta 渠道强制要求有效
        // Authenticode，未签名发行包只能落在 trial 渠道（服务端需显式
        // RELEASE_AUTHENTICODE_TRIAL_DEFERRAL=allow）。买到证书、EXE 修好后改回 stable。
        // 常量统一放在 Cloud 层：Dock 面板里的“检查更新”读的是同一个渠道。
        private const string ReleaseChannel = ReleaseChannels.Trial;
        private object? _corelApplication;
        private bool _loaded;
        private bool _disposed;
        private bool _busy;
        private bool _updateBusy;
        private bool _hostReady;
        private Button? _entryButton;

        public AddonEntry()
            : this(null)
        {
        }

        public AddonEntry(object? corelApplication)
        {
            _corelApplication = corelApplication;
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
            if (_loaded)
            {
                return;
            }

            _loaded = true;
            WriteMarker("shell-loaded");
            Content = CreateIconEntry();
        }

        private void OnUnloaded(object sender, RoutedEventArgs e)
        {
            WriteMarker("shell-unloaded");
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
            _corelApplication = null;
            ModuleRuntimeGuard.ClearRunning();
            WriteMarker("shell-disposed");
        }

        private UIElement CreateIconEntry()
        {
            var button = new Button
            {
                Width = 32,
                Height = 26,
                Padding = new Thickness(0),
                Margin = new Thickness(2),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ToolTip = "左键打开 Moyu.Cdr 悬浮 Dock；右键检查更新",
                Cursor = Cursors.Hand,
                Content = CreateMoyuIcon()
            };
            button.Click += OnEntryButtonClick;
            var menu = new ContextMenu();
            // T4-09/B：扁平分发没有模块激活记录，模块热更新链路点击必然报错。
            // 改为走“发布通道检查更新”（ReleaseUpdateChecker）：根公钥已编译进
            // 程序集，只做“发现新版本并引导下载”，不替换运行中的程序。
            var checkUpdate = new MenuItem
            {
                Header = "检查更新",
                ToolTip = "检查云端是否有新版本（需要联网）"
            };
            checkUpdate.Click += OnCheckUpdateMenuClick;
            menu.Items.Add(checkUpdate);
            button.ContextMenu = menu;
            _entryButton = button;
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

        private async void OnEntryButtonClick(object sender, RoutedEventArgs e)
        {
            if (_disposed || _busy || _updateBusy)
            {
                return;
            }

            // Host 已经 Ready 说明插件跑起来了；用户再点图标，九成是把 Dock 收起来后想重新打开。
            // 早期这里直接 return，表现就是“点图标毫无反应”，必须走重新显示而不能沉默。
            if (_hostReady)
            {
                TryReshowHostPanel();
                return;
            }

            if (ModuleStartupGate.IsLocked)
            {
                // 同一 CorelDRAW 进程内失败后不再重试；回退由下一次干净启动处理。
                WriteMarker("shell-startup-locked:" + ModuleStartupGate.Reason);
                return;
            }
            if (!ModuleOperationCoordinator.TryEnter(ModuleOperationKind.Startup))
            {
                WriteMarker("shell-click-skipped-busy");
                return;
            }

            _busy = true;
            if (_entryButton != null) _entryButton.IsEnabled = false;
            try
            {
                WriteMarker("shell-click");

                // T4-09/B：改为“扁平发布”加载。发布包不再携带模块化首装载荷
                // （bootstrap\module\module.manifest.json + package.zip），因此不走
                // ModuleBootstrapper 的验签/解包流程，直接从 Shell 所在目录加载
                // Host 程序集。改动影响：模块热更新、版本激活记录在主链路失效，
                // 恢复时需连同 A′（内置模块根公钥）一起接回。
                var hostPath = ResolveHostAssemblyPath();
                var assembly = Assembly.LoadFrom(hostPath);
                WriteMarker(
                    "shell-host-loaded:"
                    + ReadAssemblyVersionText(assembly)
                    + ":" + hostPath);
                var type = assembly.GetType("Moyu.Cdr.Host.Addons.AddonEntry", throwOnError: true);
                var show = FindShowMethod(type);
                if (show.GetParameters().Length == 2)
                {
                    show.Invoke(null, new object?[] { "/", _corelApplication });
                }
                else
                {
                    show.Invoke(null, new object[] { "/" });
                }
                WriteMarker("shell-host-show-called");

                var ready = await WaitForReadyAsync(type, TimeSpan.FromSeconds(StartupReadyTimeoutSeconds));
                if (!ready)
                {
                    var snapshot = ReadSnapshot(type);
                    throw new InvalidOperationException(
                        "host did not reach Ready with a visible dock panel: " + snapshot);
                }
                _hostReady = true;
                WriteMarker("shell-host-ready");
            }
            catch (Exception ex)
            {
                ModuleStartupGate.MarkFailed(ex.Message);
                WriteMarker("shell-error:" + ex.GetType().FullName + ":" + ex.Message);
            }
            finally
            {
                _busy = false;
                if (_entryButton != null) _entryButton.IsEnabled = true;
                ModuleOperationCoordinator.Exit(ModuleOperationKind.Startup);
            }
        }

        // 已就绪状态下重新显示 Dock：只做“加载程序集 + 调 ShowFromExternal”，
        // 不再等 Ready（Host 早已 Ready），所以点击是即时的。
        private void TryReshowHostPanel()
        {
            try
            {
                var hostPath = ResolveHostAssemblyPath();
                var assembly = Assembly.LoadFrom(hostPath);
                var type = assembly.GetType("Moyu.Cdr.Host.Addons.AddonEntry", throwOnError: true);
                var show = FindShowMethod(type);
                if (show.GetParameters().Length == 2)
                {
                    show.Invoke(null, new object?[] { "/", _corelApplication });
                }
                else
                {
                    show.Invoke(null, new object[] { "/" });
                }

                WriteMarker("shell-host-reshown");
                // 记一下 Host 自报的可见状态：若 Dock 仍未显示，日志里能直接看到原因。
                WriteMarker("shell-host-reshow-snapshot:" + ReadSnapshot(type));
            }
            catch (Exception ex)
            {
                // 这里失败不影响已运行的面板，只记日志，避免把点击变成崩溃。
                WriteMarker("shell-host-reshow-error:" + ex.GetType().FullName + ":" + ex.Message);
            }
        }

        // T4-09/B：扁平发布只认“Shell 同目录”与“Shell 同目录\App”两处，
        // 不做全局搜索。加载错版本比加载失败更难排查，宁可明确报错。
        private static string ResolveHostAssemblyPath()
        {
            var assemblyPath = typeof(AddonEntry).Assembly.Location;
            if (string.IsNullOrWhiteSpace(assemblyPath))
            {
                throw new InvalidOperationException("AddonShell assembly location is unavailable");
            }

            var shellDirectory = Path.GetDirectoryName(Path.GetFullPath(assemblyPath));
            if (string.IsNullOrWhiteSpace(shellDirectory))
            {
                throw new InvalidOperationException("AddonShell assembly directory is unavailable");
            }

            var candidates = new[]
            {
                Path.Combine(shellDirectory, "Moyu.Cdr.Host.dll"),
                Path.Combine(shellDirectory, "App", "Moyu.Cdr.Host.dll")
            };
            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate)) return candidate;
            }

            throw new FileNotFoundException(
                "Moyu.Cdr.Host.dll was not found next to the addon shell. Searched: "
                + string.Join("; ", candidates),
                candidates[0]);
        }

        private static string ReadAssemblyVersionText(Assembly assembly)
        {
            try
            {
                var name = assembly.GetName();
                var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
                var version = informational != null ? informational.InformationalVersion : name.Version?.ToString();
                return string.IsNullOrWhiteSpace(version) ? "unknown" : version!;
            }
            catch (Exception exception)
            {
                return "unknown:" + exception.Message;
            }
        }

        // CorelDRAW 作为 AddIn 宿主加载 Shell 时，AppDomain.BaseDirectory 是
        // CorelDRAW 进程目录，不是安装包的 App 目录；必须以 Shell 自己
        // 程序集的位置为准，否则会把 Addons/Trust 定位到错误目录。
        private static string GetInstallRoot()
        {
            var assemblyPath = typeof(AddonEntry).Assembly.Location;
            if (string.IsNullOrWhiteSpace(assemblyPath))
            {
                // 不能退回 AppDomain.BaseDirectory：那可能是 CorelDRAW 进程目录，
                // 会把 Addons/Trust 定位到错误位置。宁可明确失败也不写错根。
                throw new InvalidOperationException("AddonShell assembly location is unavailable");
            }
            return ModuleLayout.ResolveInstallRootFromAssemblyPath(assemblyPath);
        }

        private async void OnCheckUpdateMenuClick(object sender, RoutedEventArgs e)
        {
            if (_disposed || _updateBusy || _busy)
            {
                return;
            }
            if (!_hostReady)
            {
                // 运行状态尚未确认时不允许切换 active；先让启动流程完成。
                WriteMarker("shell-update-host-not-ready");
                MessageBox.Show(
                    "请先点击图标打开 Moyu 面板，再检查更新。",
                    "Moyu 更新",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }
            if (!ModuleOperationCoordinator.TryEnter(ModuleOperationKind.Update))
            {
                WriteMarker("shell-update-skipped-busy");
                return;
            }

            _updateBusy = true;
            try
            {
                WriteMarker("shell-update-check");
                var installRoot = GetInstallRoot();
                var endpoint = CloudEndpointConfig.Resolve(installRoot);

                // T4-09/A：扁平分发没有模块激活记录，改用“发布通道”在线更新。
                // 信任根（root 公钥）编译进程序集内嵌资源，私钥只在发布机离线保管，
                // 因此这里只能“发现新版本并引导下载”，不做静默替换运行中的程序。
                var rootTrust = ReleaseRootTrust.LoadDefault();
                if (rootTrust.Roots == null || rootTrust.Roots.Count == 0)
                {
                    WriteMarker("shell-update-no-root-trust");
                    MessageBox.Show(
                        "当前安装包没有内置更新信任根，无法联网检查更新。\n请到发布页重新下载最新安装包。",
                        "Moyu 更新",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                var clientVersion = ReadAssemblyVersionText(typeof(AddonEntry).Assembly);
                var hostVersion = ReadHostAssemblyVersionText() ?? clientVersion;
                var checker = new ReleaseUpdateChecker(
                    new ReleaseTrustStore(rootTrust),
                    new HttpReleaseFeedSource(
                        endpoint.BaseUrl,
                        15000,
                        IsLoopbackBaseUrl(endpoint.BaseUrl)),
                    endpoint.ProductId,
                    ReleaseChannel);
                var result = await Task.Run(
                    () => checker.Check(TrustedClock.UtcNow, clientVersion, hostVersion)).ConfigureAwait(true);

                WriteMarker(
                    "shell-update-result:" + result.Status + ":" + (result.LatestVersion ?? "-"));
                switch (result.Status)
                {
                    case ReleaseUpdateStatus.UpToDate:
                        MessageBox.Show(
                            "当前已是最新版本：" + result.CurrentVersion,
                            "Moyu 更新",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                        break;

                    case ReleaseUpdateStatus.Incompatible:
                        MessageBox.Show(
                            string.IsNullOrWhiteSpace(result.Message)
                                ? "当前版本与发布通道不兼容，请联系我们获取适配版本。"
                                : result.Message,
                            "Moyu 更新",
                            MessageBoxButton.OK,
                            MessageBoxImage.Information);
                        break;

                    case ReleaseUpdateStatus.Available:
                    case ReleaseUpdateStatus.Mandatory:
                        ShowAvailableUpdate(endpoint.BaseUrl, result);
                        break;
                }
            }
            catch (Exception ex)
            {
                // 检查更新失败绝不能显示成“已是最新”——那会让用户错过安全更新。
                WriteMarker("shell-update-error:" + ex.GetType().FullName + ":" + ex.Message);
                MessageBox.Show(
                    "检查更新失败：" + ex.Message + "\n\n如果网络受限，可到发布页手动下载最新安装包。",
                    "Moyu 更新",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                _updateBusy = false;
                ModuleOperationCoordinator.Exit(ModuleOperationKind.Update);
            }
        }

        // 只做“提示 + 引导下载”：直接替换 Program Files 下的宿主插件需要提权，
        // 且运行中的 DLL 无法覆盖，必须由用户手动运行安装包并重启 CorelDRAW。
        private void ShowAvailableUpdate(string baseUrl, ReleaseUpdateCheck result)
        {
            var mandatory = result.Status == ReleaseUpdateStatus.Mandatory;
            var text = (mandatory ? "发现必须安装的新版本 " : "发现新版本 ") + result.LatestVersion +
                       "（当前 " + result.CurrentVersion + "）。\n\n" +
                       "是否现在打开下载页面？下载新安装包后关闭 CorelDRAW 再安装即可。";
            var answer = MessageBox.Show(
                text,
                "Moyu 更新",
                MessageBoxButton.YesNo,
                mandatory ? MessageBoxImage.Warning : MessageBoxImage.Question);
            if (!UpdateConfirmationPolicy.IsConfirmed(answer))
            {
                WriteMarker("shell-update-dismissed:" + result.LatestVersion);
                return;
            }

            var target = ResolveDownloadUrl(baseUrl, result.DownloadPath);
            if (target == null)
            {
                MessageBox.Show(
                    "发布信息里没有下载地址，请到官网发布页获取最新安装包。",
                    "Moyu 更新",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                WriteMarker("shell-update-download-opened:" + target);
            }
            catch (Exception ex)
            {
                WriteMarker("shell-update-download-open-failed:" + ex.GetType().FullName + ":" + ex.Message);
                MessageBox.Show(
                    "无法打开浏览器，请手动访问：\n" + target,
                    "Moyu 更新",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        // DownloadPath 可能是相对路径（服务端约定），也可能已是完整 URL。
        private static string? ResolveDownloadUrl(string baseUrl, string downloadPath)
        {
            if (string.IsNullOrWhiteSpace(downloadPath))
            {
                return null;
            }
            if (Uri.TryCreate(downloadPath, UriKind.Absolute, out var absolute))
            {
                return absolute.ToString();
            }
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                return null;
            }
            return baseUrl.TrimEnd('/') + "/" + downloadPath.TrimStart('/');
        }

        // 本机自建服务（127.0.0.1/localhost）允许 http；对外地址必须 https，
        // 与 HttpReleaseFeedSource 的强校验保持一致，避免这里放宽后被绕过。
        private static bool IsLoopbackBaseUrl(string baseUrl)
        {
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
            {
                return false;
            }
            return uri.IsLoopback;
        }

        private static string? ReadHostAssemblyVersionText()
        {
            try
            {
                var assemblyPath = typeof(AddonEntry).Assembly.Location;
                if (string.IsNullOrWhiteSpace(assemblyPath))
                {
                    return null;
                }
                var directory = Path.GetDirectoryName(assemblyPath);
                if (string.IsNullOrEmpty(directory))
                {
                    return null;
                }
                var hostPath = Path.Combine(directory, "Moyu.Cdr.Host.dll");
                if (!File.Exists(hostPath))
                {
                    return null;
                }
                var version = AssemblyName.GetAssemblyName(hostPath).Version;
                return version == null
                    ? null
                    : version.ToString(version.Build >= 0 ? 3 : 2);
            }
            catch (Exception exception)
            {
                WriteMarker("shell-update-host-version-failed:" + exception.Message);
                return null;
            }
        }

        private static MethodInfo FindShowMethod(Type hostType)
        {
            var method = hostType.GetMethod(
                "ShowFromExternal",
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                types: new[] { typeof(string), typeof(object) },
                modifiers: null);
            if (method != null) return method;
            method = hostType.GetMethod("ShowFromExternal", BindingFlags.Public | BindingFlags.Static);
            if (method == null) throw new MissingMethodException(hostType.FullName, "ShowFromExternal");
            return method;
        }

        private static async Task<bool> WaitForReadyAsync(Type hostType, TimeSpan timeout)
        {
            var method = hostType.GetMethod(
                "IsReadyForStartupConfirmation",
                BindingFlags.Public | BindingFlags.Static);
            if (method == null)
            {
                WriteMarker("shell-ready-method-missing");
                return false;
            }
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    if (method.Invoke(null, null) is bool ready && ready) return true;
                }
                catch (TargetInvocationException exception)
                {
                    WriteMarker("shell-ready-check-error:" + exception.InnerException?.Message);
                    return false;
                }
                await Task.Delay(150).ConfigureAwait(true);
            }
            return false;
        }

        private static string ReadSnapshot(Type hostType)
        {
            try
            {
                var method = hostType.GetMethod(
                    "GetStartupSnapshotText",
                    BindingFlags.Public | BindingFlags.Static);
                return method?.Invoke(null, null) as string ?? "snapshot-missing";
            }
            catch (Exception exception)
            {
                return "snapshot-error:" + exception.Message;
            }
        }

        private static void WriteMarker(string state)
        {
            if (!ShouldWriteMarker(state))
            {
                return;
            }

            try
            {
                var root = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Moyu.Cdr",
                    "Logs");
                Directory.CreateDirectory(root);
                var path = Path.Combine(root, "coreldraw-addon-shell.log");
                File.AppendAllText(path, DateTimeOffset.Now.ToString("O") + " " + state + Environment.NewLine);
            }
            catch
            {
            }
        }

        private static bool ShouldWriteMarker(string state)
        {
            if (string.Equals(
                Environment.GetEnvironmentVariable("MOYU_ADDON_ENTRY_LOG"),
                "1",
                StringComparison.Ordinal))
            {
                return true;
            }

            return state.StartsWith("shell-click", StringComparison.Ordinal) ||
                state.StartsWith("shell-bootstrap", StringComparison.Ordinal) ||
                state.StartsWith("shell-host", StringComparison.Ordinal) ||
                state.StartsWith("shell-ready", StringComparison.Ordinal) ||
                state.StartsWith("shell-startup-locked", StringComparison.Ordinal) ||
                state.StartsWith("shell-update", StringComparison.Ordinal) ||
                state.StartsWith("shell-error", StringComparison.Ordinal);
        }
    }
}
