using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Cloud.Modules;

namespace Moyu.Cdr.AddonShell.Addons
{
    public sealed class AddonEntry : UserControl, IDisposable
    {
        private const int StartupReadyTimeoutSeconds = 20;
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
            // T4-09/B：扁平分发阶段没有模块激活记录，热更新链路点击必然报错，
            // 因此先禁用入口而不是留一个会弹错的菜单项。恢复 A′ 时改回可用。
            var checkUpdate = new MenuItem
            {
                Header = "检查更新",
                IsEnabled = false,
                ToolTip = "当前发布为扁平分发，在线模块更新未启用"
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
            if (_disposed || _busy || _updateBusy || _hostReady)
            {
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
                    "请先完成模块启动并确认宿主已就绪，再检查更新。",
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
                var active = new ModuleActivationStore(installRoot).ReadActive();
                if (active == null)
                {
                    MessageBox.Show(
                        "当前还没有已安装的模块版本，请先点击图标完成首次安装。",
                        "Moyu 更新",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                var endpoint = CloudEndpointConfig.Resolve(installRoot);
                // 复用宿主现有的云授权门，不另建 CloudLicenseService，避免
                // 更新入口与业务入口各自注册设备/持有不同会话。
                var license = CloudGateRuntime.GetGate(endpoint.BaseUrl, endpoint.ProductId);
                if (license == null)
                {
                    throw new InvalidOperationException(
                        "云授权入口未初始化，请重启 CorelDRAW 或查看日志");
                }
                var modules = await Task.Run(
                    () => license.ListModules()).ConfigureAwait(true);
                var update = ModuleUpdateService.FindUpdate(modules, active.ModuleKey, active.Version);
                if (update == null)
                {
                    MessageBox.Show(
                        "当前已是最新版本：" + active.Version,
                        "Moyu 更新",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                    return;
                }

                // MessageBox 只在 UI 线程问一次；取消时 coordinator 不调用 install
                // 回调，因此不会刷新 keyring、下载或安装模块制品，也不会改变
                // active/attempt；确认前已经执行的 ListModules、日志和 session
                // 写入不属于“模块状态无变化”的保证范围。
                var confirmed = UpdateConfirmationPolicy.IsConfirmed(MessageBox.Show(
                    "发现新版本 " + update.AvailableVersion + "（当前 " + update.CurrentVersion +
                    "）。\n是否现在下载并安装？安装后需要重启 CorelDRAW 才生效。",
                    "Moyu 更新",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question));
                var refresh = new ModuleKeyringRefreshService(
                    new CloudKeyringOnlineSource(license.BaseUrl),
                    new ModuleKeyringCache());
                var cachePath = ModuleLayout.GetKeyringCachePath(installRoot);
                var accessToken = license.State.AccessToken;
                var result = await Task.Run(
                    () => ModuleUpdateService.InstallAfterConfirmation(
                        update,
                        _ => confirmed,
                        _ =>
                        {
                            var keyring = refresh.Refresh(cachePath, false, DateTime.UtcNow);
                            var api = CloudGateRuntime.CreateApiClient(license);
                            return ModuleUpdateService.DownloadAndInstall(
                                api,
                                accessToken,
                                update.Release,
                                installRoot,
                                DateTime.UtcNow,
                                keyring.Trust);
                        })).ConfigureAwait(true);
                if (result == null)
                {
                    WriteMarker("shell-update-cancelled:" + update.AvailableVersion);
                    return;
                }

                WriteMarker("shell-update-confirmed:" + update.AvailableVersion);
                WriteMarker("shell-update-installed:" + result.NewVersion);
                MessageBox.Show(
                    "新版本 " + result.NewVersion + " 已安装并完成验签。\n请重启 CorelDRAW 后生效；重启前仍使用 " +
                    result.PreviousVersion + "。",
                    "Moyu 更新",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                WriteMarker("shell-update-error:" + ex.GetType().FullName + ":" + ex.Message);
                MessageBox.Show(
                    "更新失败：" + ex.Message,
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
