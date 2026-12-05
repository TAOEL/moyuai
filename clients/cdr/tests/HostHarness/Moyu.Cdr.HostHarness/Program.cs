using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Host.Lifecycle;
using Moyu.Cdr.Infrastructure.Config;
using Moyu.Cdr.Tests.Support;

namespace Moyu.Cdr.HostHarness
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            if (Array.IndexOf(args, "--verify-release-assets") >= 0)
            {
                Environment.ExitCode = RunVerifyReleaseAssets(args) ? 0 : 1;
                return;
            }

            if (Array.IndexOf(args, "--prepare-module-smoke") >= 0)
            {
                Environment.ExitCode = RunPrepareModuleSmoke(args) ? 0 : 1;
                return;
            }

            if (Array.IndexOf(args, "--module-load-smoke") >= 0)
            {
                Environment.ExitCode = RunModuleLoadSmoke(args) ? 0 : 1;
                return;
            }

            if (Array.IndexOf(args, "--module-bootstrap-smoke") >= 0)
            {
                Environment.ExitCode = RunModuleBootstrapSmoke(args) ? 0 : 1;
                return;
            }

            // 离屏渲染 Fluent 工作台面板，便于不启动 CorelDRAW 时验收界面。
            var snapshotIndex = Array.IndexOf(args, "--fluent-snapshot");
            if (snapshotIndex >= 0 && snapshotIndex + 1 < args.Length)
            {
                var width = ParseInt(ReadArgumentValue(args, "--fluent-snapshot-width"), 920);
                var height = ParseInt(ReadArgumentValue(args, "--fluent-snapshot-height"), 600);
                var toastPath = ReadArgumentValue(args, "--fluent-snapshot-toast");
                // 不传时默认深色，保持既有截图口径不变。
                var theme = ReadArgumentValue(args, "--fluent-theme") ?? "dark";
                Environment.ExitCode = FluentSnapshot.Run(args[snapshotIndex + 1], toastPath, width, height, theme) ? 0 : 1;
                return;
            }

            var app = new Application
            {
                ShutdownMode = HasAutomationArgument(args) ? ShutdownMode.OnExplicitShutdown : ShutdownMode.OnMainWindowClose
            };

            PluginLifecycleManager? lifecycleManager = null;

            try
            {
                lifecycleManager = new PluginLifecycleManager(null, CreateConfigStore(args));
                lifecycleManager.Start(corelApplication: null);

                if (TryReadPanelStressCount(args, out var count))
                {
                    var delayMs = ReadDelayMs(args);
                    var reportPath = ReadArgumentValue(args, "--report");
                    var manager = lifecycleManager;
                    app.Dispatcher.BeginInvoke(new Action(async () =>
                    {
                        try
                        {
                            await RunPanelStressAsync(manager, count, delayMs, reportPath).ConfigureAwait(true);
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine(ex);
                            Environment.ExitCode = 1;
                        }
                        finally
                        {
                            app.Shutdown();
                        }
                    }));

                    app.Run();
                    return;
                }

                if (TryReadRecoveryStressCount(args, out var recoveryCount))
                {
                    var delayMs = ReadDelayMs(args);
                    var reportPath = ReadArgumentValue(args, "--report");
                    var manager = lifecycleManager;
                    app.Dispatcher.BeginInvoke(new Action(async () =>
                    {
                        try
                        {
                            await RunRecoveryStressAsync(manager, recoveryCount, delayMs, reportPath).ConfigureAwait(true);
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine(ex);
                            Environment.ExitCode = 1;
                        }
                        finally
                        {
                            app.Shutdown();
                        }
                    }));

                    app.Run();
                    return;
                }

                if (TryReadDocumentCloseStressCount(args, out var documentCloseCount))
                {
                    var delayMs = ReadDelayMs(args);
                    var reportPath = ReadArgumentValue(args, "--report");
                    var manager = lifecycleManager;
                    app.Dispatcher.BeginInvoke(new Action(async () =>
                    {
                        try
                        {
                            await RunDocumentCloseStressAsync(manager, documentCloseCount, delayMs, reportPath).ConfigureAwait(true);
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine(ex);
                            Environment.ExitCode = 1;
                        }
                        finally
                        {
                            app.Shutdown();
                        }
                    }));

                    app.Run();
                    return;
                }

                if (TryReadHostEventStressCount(args, out var hostEventCount))
                {
                    var delayMs = ReadDelayMs(args);
                    var reportPath = ReadArgumentValue(args, "--report");
                    var manager = lifecycleManager;
                    app.Dispatcher.BeginInvoke(new Action(async () =>
                    {
                        try
                        {
                            await RunHostEventStressAsync(manager, hostEventCount, delayMs, reportPath).ConfigureAwait(true);
                        }
                        catch (Exception ex)
                        {
                            Console.Error.WriteLine(ex);
                            Environment.ExitCode = 1;
                        }
                        finally
                        {
                            app.Shutdown();
                        }
                    }));

                    app.Run();
                    return;
                }

                var window = new HostHarnessWindow(lifecycleManager);
                app.Run(window);
            }
            finally
            {
                lifecycleManager?.Dispose();
            }
        }

        // 隔离验证“首装 -> 真实 Host Ready -> 启动确认 -> 运行中吊销”。
        // 只使用临时安装根和测试根；不接触真实 CorelDRAW。
        private static bool RunModuleBootstrapSmoke(string[] args)
        {
            var root = ReadRequiredArgument(args, "--install-root");
            var reportPath = ReadArgumentValue(args, "--report");
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var passed = false;
            string? error = null;
            app.Dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    passed = await ExecuteModuleBootstrapSmoke(root, reportPath).ConfigureAwait(true);
                }
                catch (Exception exception)
                {
                    error = exception.GetType().Name + ": " + exception.Message;
                    Console.Error.WriteLine(exception);
                }
                finally
                {
                    app.Shutdown();
                }
            }));
            app.Run();
            if (!string.IsNullOrWhiteSpace(reportPath))
            {
                File.WriteAllText(
                    reportPath,
                    "{\"passed\":" + (passed ? "true" : "false")
                    + ",\"error\":\"" + (error ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"")
                    + "\",\"installRoot\":\"" + root.Replace("\\", "\\\\") + "\"}");
            }
            Console.WriteLine(passed ? "MODULE_BOOTSTRAP PASSED" : "MODULE_BOOTSTRAP FAILED");
            if (!passed && !string.IsNullOrWhiteSpace(error)) Console.WriteLine("- " + error);
            return passed;
        }

        private static async Task<bool> ExecuteModuleBootstrapSmoke(string root, string? reportPath)
        {
            ModuleRuntimeGuard.ResetForTests();
            Directory.CreateDirectory(root);
            var mainPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Moyu.Cdr.Host.dll");
            var fixture = ModuleTestBootstrapPackage.Build(
                mainPath,
                root,
                "module.test.bootstrap",
                "1.0.0",
                DateTime.UtcNow);
            var cachePath = ModuleLayout.GetKeyringCachePath(root);
            var keyringJson = File.ReadAllText(fixture.KeyringPath);
            var bootstrapper = new ModuleBootstrapper((installed, now) =>
                ModuleTestTrust.SaveAndLoadCache(cachePath, keyringJson, fixture.RootKeysPath, now));

            var result = await Task.Run(() => bootstrapper.Prepare(root, DateTime.UtcNow)).ConfigureAwait(true);
            var active = new ModuleActivationStore(root).ReadActive();
            if (active == null) throw new InvalidOperationException("active.json was not written");
            if (!File.Exists(Path.Combine(result.VersionDirectory, "install-record.json")))
            {
                throw new InvalidOperationException("install-record.json was not written");
            }
            if (!File.Exists(cachePath)) throw new InvalidOperationException("keyring cache was not written");

            InstalledModuleLoader.EnsureAssemblyResolverWithTrust(result.VersionDirectory, result.Trust);
            var hostAssembly = InstalledModuleLoader.LoadFromTrust(
                result.VersionDirectory,
                result.RelativeAssemblyPath,
                result.Trust,
                DateTime.UtcNow);
            var entryType = hostAssembly.GetType("Moyu.Cdr.Host.Addons.AddonEntry", throwOnError: true);
            var show = entryType.GetMethod(
                "ShowFromExternal",
                BindingFlags.Public | BindingFlags.Static,
                null,
                new[] { typeof(string), typeof(object) },
                null);
            var isReady = entryType.GetMethod("IsReadyForStartupConfirmation", BindingFlags.Public | BindingFlags.Static);
            var snapshotText = entryType.GetMethod("GetStartupSnapshotText", BindingFlags.Public | BindingFlags.Static);
            show.Invoke(null, new object[] { "/", (object)null! });

            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (DateTime.UtcNow < deadline)
            {
                if ((bool)isReady.Invoke(null, null)) break;
                await Task.Delay(150).ConfigureAwait(true);
            }
            if (!(bool)isReady.Invoke(null, null))
            {
                var snapshot = (string)snapshotText.Invoke(null, null);
                bootstrapper.RecordStartupFailure(result, snapshot, DateTime.UtcNow);
                throw new InvalidOperationException("host did not become Ready: " + snapshot);
            }
            bootstrapper.ConfirmStartup(result, DateTime.UtcNow);
            if (!ModuleVersionStateStore.HasSuccessfulStart(result.VersionDirectory))
            {
                throw new InvalidOperationException("version-state.json was not written after Ready");
            }
            if (File.Exists(new ModuleActivationStore(root).AttemptPath))
            {
                throw new InvalidOperationException("activation attempt was not cleared after Ready");
            }

            // 运行中吊销：active 已指向当前版本，吊销后下一条业务命令必须被拦。
            var revoked = ModuleTestPackage.Build(
                mainPath,
                null,
                Path.Combine(root, "revoked"),
                "module.test.revoked",
                "1.0.0",
                DateTime.UtcNow,
                "Moyu.Cdr.Host.dll",
                null,
                "revoked",
                false);
            var revokedTrust = ModuleTestTrust.Create(revoked.KeyringPath, revoked.RootKeysPath, DateTime.UtcNow);
            ModuleRuntimeGuard.ObserveTrust(revokedTrust);
            if (!ModuleRuntimeGuard.IsBlocked)
            {
                throw new InvalidOperationException("runtime revocation did not block the current version");
            }

            if (!string.IsNullOrWhiteSpace(reportPath))
            {
                // 报告由外层统一写；这里只把关键结果打到 stdout，便于脚本断言。
                Console.WriteLine("- Version: " + result.Version);
                Console.WriteLine("- VersionDirectory: " + result.VersionDirectory);
                Console.WriteLine("- RuntimeBlocked: true");
            }
            return true;
        }

        // 验证官方打包脚本产出的 bootstrap/trust 资产能被 C# 侧原样解析和验签。
        // 这是打包脚本与客户端信任链之间的契约测试，不启动 CorelDRAW。
        private static bool RunVerifyReleaseAssets(string[] args)
        {
            try
            {
                var bootstrapDir = ReadRequiredArgument(args, "--bootstrap-dir");
                var trustDir = ReadRequiredArgument(args, "--trust-dir");
                var manifestPath = Path.Combine(bootstrapDir, "module.manifest.json");
                var packagePath = Path.Combine(bootstrapDir, "package.zip");
                var keyringPath = Path.Combine(trustDir, "keyring.json");
                var rootKeysPath = Path.Combine(trustDir, "root-keys.json");
                var cachePath = Path.Combine(trustDir, "keyring-cache.json");

                var manifest = ModuleManifestCodec.Parse(File.ReadAllText(manifestPath));
                var keyringJson = File.ReadAllText(keyringPath);
                var keyring = ModuleKeyringCodec.Parse(keyringJson);
                var rootMap = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(rootKeysPath))
                    as IDictionary<string, object>;
                if (rootMap == null) throw new InvalidOperationException("root-keys.json must be an object");
                var roots = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var pair in rootMap)
                {
                    roots[pair.Key] = pair.Value as string;
                }
                if (!ModuleKeyringCodec.VerifyRootSignature(keyring, roots))
                {
                    throw new InvalidOperationException("keyring root signature is invalid");
                }

                var packageBytes = File.ReadAllBytes(packagePath);
                if (ModuleHashes.Sha256Hex(packageBytes) != manifest.PackageHash)
                {
                    throw new InvalidOperationException("packageHash does not match package.zip");
                }
                if (packageBytes.LongLength != manifest.PackageSize)
                {
                    throw new InvalidOperationException("packageSize does not match package.zip");
                }
                var key = keyring.Keys.FirstOrDefault(candidate => candidate.KeyId == manifest.KeyId);
                if (key == null) throw new InvalidOperationException("manifest keyId is missing from keyring");
                if (!ModuleSignatureVerifier.VerifyManifest(manifest, key.PublicKeySpki))
                {
                    throw new InvalidOperationException("manifest signature is invalid");
                }

                var cache = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(cachePath))
                    as IDictionary<string, object>;
                if (!Equals(cache["schema"], "moyu.module.keyring-cache.v1"))
                {
                    throw new InvalidOperationException("keyring-cache.json schema is invalid");
                }
                var cachedKeyringJson = cache["keyringJson"] as string;
                if (string.IsNullOrWhiteSpace(cachedKeyringJson))
                {
                    throw new InvalidOperationException("keyring-cache.json keyringJson is missing");
                }
                var cachedKeyring = ModuleKeyringCodec.Parse(cachedKeyringJson);
                if (ModuleHashes.Sha256Hex(ModuleKeyringCodec.Canonicalize(cachedKeyring)) !=
                    ModuleHashes.Sha256Hex(ModuleKeyringCodec.Canonicalize(keyring)))
                {
                    throw new InvalidOperationException("keyring-cache.json keyringJson does not match keyring.json");
                }

                Console.WriteLine("RELEASE_ASSETS PASSED");
                Console.WriteLine("manifest=" + manifest.SignedAt + " packageSize=" + packageBytes.Length);
                return true;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                Console.WriteLine("RELEASE_ASSETS FAILED");
                return false;
            }
        }

        // 隔离进程生成真实签名包；只用于测试宿主，不进入生产程序。
        private static bool RunPrepareModuleSmoke(string[] args)
        {
            try
            {
                var mainPath = ReadRequiredArgument(args, "--main");
                var ancillaryPath = ReadArgumentValue(args, "--ancillary");
                var outputRoot = ReadRequiredArgument(args, "--out");
                var moduleKey = ReadArgumentValue(args, "--module-key") ?? "module.smoke.component";
                var version = ReadArgumentValue(args, "--version") ?? "1.0.0";
                var mainEntryName = ReadArgumentValue(args, "--main-entry") ?? string.Empty;
                var ancillaryEntryName = ReadArgumentValue(args, "--ancillary-entry") ?? string.Empty;
                var fixture = ModuleTestPackage.Build(
                    mainPath,
                    ancillaryPath ?? string.Empty,
                    outputRoot,
                    moduleKey,
                    version,
                    DateTime.UtcNow,
                    mainEntryName,
                    ancillaryEntryName);
                Console.WriteLine("MODULE_PREPARE PASSED");
                Console.WriteLine("- InstallDirectory: " + fixture.InstallDirectory);
                Console.WriteLine("- KeyringPath: " + fixture.KeyringPath);
                Console.WriteLine("- RootKeysPath: " + fixture.RootKeysPath);
                return true;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine("MODULE_PREPARE FAILED: " + exception.GetType().FullName + ": " + exception.Message);
                return false;
            }
        }

        // 隔离进程验证“主 DLL 自己触发附属 DLL 加载”：normal 模式不注册解析器，
        // 依赖 CLR 按主 DLL 目录正常查找；resolver 模式只依赖 AssemblyResolve 回调。
        // 两种模式都先给主 DLL 过 package.zip 门禁，并在调用后打印附属 DLL 的实际路径。
        private static bool RunModuleLoadSmoke(string[] args)
        {
            var loadMode = "normal";
            var resolverEvents = 0;
            try
            {
                var installDirectory = ReadRequiredArgument(args, "--install-dir");
                var keyringPath = ReadRequiredArgument(args, "--keyring");
                var rootKeysPath = ReadRequiredArgument(args, "--root-keys");
                var relativeAssembly = ReadRequiredArgument(args, "--main");
                loadMode = (ReadArgumentValue(args, "--load-mode") ?? "normal").Trim();
                var invokeType = ReadRequiredArgument(args, "--invoke-type");
                var invokeMethod = ReadRequiredArgument(args, "--invoke-method");
                var stageAncillaryPath = ReadArgumentValue(args, "--stage-ancillary");
                var now = DateTime.UtcNow;

                var mainAssembly = ModuleTestTrust.LoadAssembly(
                    installDirectory,
                    relativeAssembly,
                    keyringPath,
                    rootKeysPath,
                    now);
                var invoke = CreateInvoker(mainAssembly, invokeType, invokeMethod);
                if (string.Equals(loadMode, "resolver", StringComparison.OrdinalIgnoreCase))
                {
                    var counter = new ResolveEventHandler((sender, eventArgs) =>
                    {
                        resolverEvents++;
                        return null;
                    });
                    // 计数器必须先于门禁解析器注册，并在真正调用主 DLL 期间保持；
                    // 这样能证明失败后的第二次加载确实经过 AssemblyResolve。
                    AppDomain.CurrentDomain.AssemblyResolve += counter;
                    ModuleTestTrust.EnsureResolver(installDirectory, keyringPath, rootKeysPath, now);
                }
                else if (!string.Equals(loadMode, "normal", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException("--load-mode must be normal or resolver.");
                }

                // 解析器拒绝场景必须在主 DLL 过门禁之后再放入未签/篡改附属 DLL，
                // 否则主 DLL 加载前的同目录预检会先拒绝，测不到 AssemblyResolve 回调。
                if (!string.IsNullOrWhiteSpace(stageAncillaryPath))
                {
                    var stagedName = Path.GetFileName(stageAncillaryPath);
                    File.Copy(stageAncillaryPath, Path.Combine(installDirectory, stagedName), true);
                }

                var result = invoke();

                Console.WriteLine("MODULE_LOAD_SMOKE PASSED");
                Console.WriteLine("- LoadMode: " + loadMode);
                Console.WriteLine("- MainPath: " + mainAssembly.Location);
                Console.WriteLine("- MainAssembly: " + mainAssembly.FullName);
                Console.WriteLine("- MainResult: " + result);
                if (string.Equals(loadMode, "resolver", StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine("- ResolverEvents: " + resolverEvents);
                }
                return true;
            }
            catch (Exception exception)
            {
                var inner = exception is TargetInvocationException && exception.InnerException != null
                    ? exception.InnerException
                    : exception;
                Console.Error.WriteLine("MODULE_LOAD_SMOKE FAILED: " + inner.GetType().FullName + ": " + inner.Message);
                if (string.Equals(loadMode, "resolver", StringComparison.OrdinalIgnoreCase))
                {
                    Console.Error.WriteLine("- ResolverEvents: " + resolverEvents);
                }
                return false;
            }
        }

        private static Func<object> CreateInvoker(Assembly mainAssembly, string invokeType, string invokeMethod)
        {
            var type = mainAssembly.GetType(invokeType, throwOnError: true);
            var method = type.GetMethod(
                invokeMethod,
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                types: Type.EmptyTypes,
                modifiers: null);
            if (method == null)
            {
                throw new MissingMethodException(invokeType, invokeMethod);
            }
            return () =>
            {
                var result = method.Invoke(null, new object[0]);
                if (result == null)
                {
                    throw new InvalidOperationException("main assembly returned null.");
                }
                return result;
            };
        }

        private static string ReadRequiredArgument(string[] args, string name)
        {
            var value = ReadArgumentValue(args, name);
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException(name + " is required.");
            }
            return value!;
        }

        private static async Task RunPanelStressAsync(PluginLifecycleManager lifecycleManager, int count, int delayMs, string? reportPath)
        {
            var lines = new List<string>
            {
                "# Moyu.Cdr HostHarness Panel Stress Report",
                string.Empty,
                "- StartedAt: " + DateTimeOffset.Now.ToString("o"),
                "- Iterations: " + count,
                "- DelayMs: " + delayMs
            };

            for (var i = 0; i < count; i++)
            {
                lifecycleManager.ShowPanel();
                await Task.Delay(delayMs).ConfigureAwait(true);
                lifecycleManager.HidePanel();
                await Task.Delay(delayMs).ConfigureAwait(true);
            }

            await WaitUntilReadyAsync(lifecycleManager, TimeSpan.FromSeconds(8), delayMs).ConfigureAwait(true);

            var snapshot = lifecycleManager.GetStabilitySnapshot();
            lines.Add("- CompletedAt: " + DateTimeOffset.Now.ToString("o"));
            lines.Add(string.Empty);
            lines.Add("## Snapshot");
            lines.Add(string.Empty);
            lines.Add("- State: " + snapshot.State);
            lines.Add("- ConfiguredDockHostMode: " + snapshot.ConfiguredDockHostMode);
            lines.Add("- ActiveDockPanelHostType: " + snapshot.ActiveDockPanelHostType);
            lines.Add("- ActiveDockPanelHostKind: " + snapshot.ActiveDockPanelHostKind);
            lines.Add("- ActiveDockerAdapterType: " + snapshot.ActiveDockerAdapterType);
            lines.Add("- IsDockerAdapterAttached: " + snapshot.IsDockerAdapterAttached);
            lines.Add("- DockHostFallbackCount: " + snapshot.DockHostFallbackCount);
            lines.Add("- HasDockPanel: " + snapshot.HasDockPanel);
            lines.Add("- IsPanelVisible: " + snapshot.IsPanelVisible);
            lines.Add("- HasWebViewManager: " + snapshot.HasWebViewManager);
            lines.Add("- IsWebViewInitialized: " + snapshot.IsWebViewInitialized);
            lines.Add("- WebViewCreateCount: " + snapshot.WebViewCreateCount);
            lines.Add("- WebViewAttachCallCount: " + snapshot.WebViewAttachCallCount);
            lines.Add("- BrowserRecoveryCount: " + snapshot.BrowserRecoveryCount);
            lines.Add("- DocumentCloseCancelCount: " + snapshot.DocumentCloseCancelCount);
            lines.Add("- DocumentActivatedCancelCount: " + snapshot.DocumentActivatedCancelCount);
            lines.Add("- SelectionChangedEventCount: " + snapshot.SelectionChangedEventCount);
            lines.Add("- HostShutdownCancelCount: " + snapshot.HostShutdownCancelCount);
            lines.Add(string.Empty);
            lines.Add("## Result");
            lines.Add(string.Empty);

            var passed = snapshot.State == Moyu.Cdr.Shared.PluginState.Ready && snapshot.WebViewCreateCount <= 1;
            if (string.Equals(snapshot.ConfiguredDockHostMode, DockHostModes.CorelDocker, StringComparison.OrdinalIgnoreCase))
            {
                passed = passed
                    && string.Equals(snapshot.ActiveDockPanelHostType, nameof(Moyu.Cdr.Host.Docking.DebugDockPanelHost), StringComparison.Ordinal)
                    && snapshot.DockHostFallbackCount > 0;
            }

            lines.Add(passed ? "PASSED" : "FAILED");

            foreach (var line in lines)
            {
                Console.WriteLine(line);
            }

            if (!string.IsNullOrWhiteSpace(reportPath))
            {
                var directory = Path.GetDirectoryName(reportPath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllLines(reportPath, lines);
            }

            if (!passed)
            {
                throw new InvalidOperationException("Panel stress did not return to Ready or more than one WebView2 control was created.");
            }
        }

        private static async Task RunDocumentCloseStressAsync(PluginLifecycleManager lifecycleManager, int count, int delayMs, string? reportPath)
        {
            var lines = new List<string>
            {
                "# Moyu.Cdr HostHarness Document Close Stress Report",
                string.Empty,
                "- StartedAt: " + DateTimeOffset.Now.ToString("o"),
                "- Iterations: " + count,
                "- DelayMs: " + delayMs
            };

            lifecycleManager.ShowPanel();

            for (var i = 0; i < count; i++)
            {
                await Task.Delay(delayMs).ConfigureAwait(true);
                lifecycleManager.NotifyDocumentClosing();
                await Task.Delay(delayMs).ConfigureAwait(true);
            }

            await WaitUntilReadyAsync(lifecycleManager, TimeSpan.FromSeconds(8), delayMs).ConfigureAwait(true);

            var snapshot = lifecycleManager.GetStabilitySnapshot();
            lines.Add("- CompletedAt: " + DateTimeOffset.Now.ToString("o"));
            lines.Add(string.Empty);
            lines.Add("## Snapshot");
            lines.Add(string.Empty);
            lines.Add("- State: " + snapshot.State);
            lines.Add("- ConfiguredDockHostMode: " + snapshot.ConfiguredDockHostMode);
            lines.Add("- ActiveDockPanelHostType: " + snapshot.ActiveDockPanelHostType);
            lines.Add("- ActiveDockPanelHostKind: " + snapshot.ActiveDockPanelHostKind);
            lines.Add("- ActiveDockerAdapterType: " + snapshot.ActiveDockerAdapterType);
            lines.Add("- IsDockerAdapterAttached: " + snapshot.IsDockerAdapterAttached);
            lines.Add("- DockHostFallbackCount: " + snapshot.DockHostFallbackCount);
            lines.Add("- HasDockPanel: " + snapshot.HasDockPanel);
            lines.Add("- IsPanelVisible: " + snapshot.IsPanelVisible);
            lines.Add("- HasWebViewManager: " + snapshot.HasWebViewManager);
            lines.Add("- IsWebViewInitialized: " + snapshot.IsWebViewInitialized);
            lines.Add("- WebViewCreateCount: " + snapshot.WebViewCreateCount);
            lines.Add("- WebViewAttachCallCount: " + snapshot.WebViewAttachCallCount);
            lines.Add("- BrowserRecoveryCount: " + snapshot.BrowserRecoveryCount);
            lines.Add("- DocumentCloseCancelCount: " + snapshot.DocumentCloseCancelCount);
            lines.Add("- DocumentActivatedCancelCount: " + snapshot.DocumentActivatedCancelCount);
            lines.Add("- SelectionChangedEventCount: " + snapshot.SelectionChangedEventCount);
            lines.Add("- HostShutdownCancelCount: " + snapshot.HostShutdownCancelCount);
            lines.Add(string.Empty);
            lines.Add("## Result");
            lines.Add(string.Empty);

            var passed = snapshot.State == Moyu.Cdr.Shared.PluginState.Ready && snapshot.DocumentCloseCancelCount >= count;
            lines.Add(passed ? "PASSED" : "FAILED");

            foreach (var line in lines)
            {
                Console.WriteLine(line);
            }

            if (!string.IsNullOrWhiteSpace(reportPath))
            {
                var directory = Path.GetDirectoryName(reportPath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllLines(reportPath, lines);
            }

            if (!passed)
            {
                throw new InvalidOperationException("Document close stress did not return to Ready or did not cancel expected tasks.");
            }
        }

        private static async Task RunRecoveryStressAsync(PluginLifecycleManager lifecycleManager, int count, int delayMs, string? reportPath)
        {
            var lines = new List<string>
            {
                "# Moyu.Cdr HostHarness Recovery Stress Report",
                string.Empty,
                "- StartedAt: " + DateTimeOffset.Now.ToString("o"),
                "- Iterations: " + count,
                "- DelayMs: " + delayMs
            };

            lifecycleManager.ShowPanel();

            for (var i = 0; i < count; i++)
            {
                await Task.Delay(delayMs).ConfigureAwait(true);
                lifecycleManager.SimulateBrowserFailureForDiagnostics();
                await Task.Delay(delayMs).ConfigureAwait(true);
            }

            var snapshot = lifecycleManager.GetStabilitySnapshot();
            lines.Add("- CompletedAt: " + DateTimeOffset.Now.ToString("o"));
            lines.Add(string.Empty);
            lines.Add("## Snapshot");
            lines.Add(string.Empty);
            lines.Add("- State: " + snapshot.State);
            lines.Add("- ConfiguredDockHostMode: " + snapshot.ConfiguredDockHostMode);
            lines.Add("- ActiveDockPanelHostType: " + snapshot.ActiveDockPanelHostType);
            lines.Add("- ActiveDockPanelHostKind: " + snapshot.ActiveDockPanelHostKind);
            lines.Add("- ActiveDockerAdapterType: " + snapshot.ActiveDockerAdapterType);
            lines.Add("- IsDockerAdapterAttached: " + snapshot.IsDockerAdapterAttached);
            lines.Add("- DockHostFallbackCount: " + snapshot.DockHostFallbackCount);
            lines.Add("- HasDockPanel: " + snapshot.HasDockPanel);
            lines.Add("- IsPanelVisible: " + snapshot.IsPanelVisible);
            lines.Add("- HasWebViewManager: " + snapshot.HasWebViewManager);
            lines.Add("- IsWebViewInitialized: " + snapshot.IsWebViewInitialized);
            lines.Add("- WebViewCreateCount: " + snapshot.WebViewCreateCount);
            lines.Add("- WebViewAttachCallCount: " + snapshot.WebViewAttachCallCount);
            lines.Add("- BrowserRecoveryCount: " + snapshot.BrowserRecoveryCount);
            lines.Add("- DocumentCloseCancelCount: " + snapshot.DocumentCloseCancelCount);
            lines.Add("- DocumentActivatedCancelCount: " + snapshot.DocumentActivatedCancelCount);
            lines.Add("- SelectionChangedEventCount: " + snapshot.SelectionChangedEventCount);
            lines.Add("- HostShutdownCancelCount: " + snapshot.HostShutdownCancelCount);
            lines.Add(string.Empty);
            lines.Add("## Result");
            lines.Add(string.Empty);

            var passed = snapshot.State == Moyu.Cdr.Shared.PluginState.Ready && snapshot.BrowserRecoveryCount >= count;
            lines.Add(passed ? "PASSED" : "FAILED");

            foreach (var line in lines)
            {
                Console.WriteLine(line);
            }

            if (!string.IsNullOrWhiteSpace(reportPath))
            {
                var directory = Path.GetDirectoryName(reportPath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllLines(reportPath, lines);
            }

            if (!passed)
            {
                throw new InvalidOperationException("Browser recovery stress did not return to Ready.");
            }
        }

        private static async Task RunHostEventStressAsync(PluginLifecycleManager lifecycleManager, int count, int delayMs, string? reportPath)
        {
            var lines = new List<string>
            {
                "# Moyu.Cdr HostHarness Host Event Stress Report",
                string.Empty,
                "- StartedAt: " + DateTimeOffset.Now.ToString("o"),
                "- Iterations: " + count,
                "- DelayMs: " + delayMs
            };

            lifecycleManager.ShowPanel();

            for (var i = 0; i < count; i++)
            {
                await Task.Delay(delayMs).ConfigureAwait(true);
                lifecycleManager.NotifyDocumentActivated();
                await Task.Delay(delayMs).ConfigureAwait(true);
                lifecycleManager.NotifySelectionChanged();
                await Task.Delay(delayMs).ConfigureAwait(true);
                lifecycleManager.NotifyDocumentClosing();
            }

            await Task.Delay(delayMs).ConfigureAwait(true);
            lifecycleManager.NotifyHostShuttingDown();
            await WaitUntilReadyAsync(lifecycleManager, TimeSpan.FromSeconds(8), delayMs).ConfigureAwait(true);

            var snapshot = lifecycleManager.GetStabilitySnapshot();
            lines.Add("- CompletedAt: " + DateTimeOffset.Now.ToString("o"));
            lines.Add(string.Empty);
            lines.Add("## Snapshot");
            lines.Add(string.Empty);
            lines.Add("- State: " + snapshot.State);
            lines.Add("- ConfiguredDockHostMode: " + snapshot.ConfiguredDockHostMode);
            lines.Add("- ActiveDockPanelHostType: " + snapshot.ActiveDockPanelHostType);
            lines.Add("- ActiveDockPanelHostKind: " + snapshot.ActiveDockPanelHostKind);
            lines.Add("- ActiveDockerAdapterType: " + snapshot.ActiveDockerAdapterType);
            lines.Add("- IsDockerAdapterAttached: " + snapshot.IsDockerAdapterAttached);
            lines.Add("- DockHostFallbackCount: " + snapshot.DockHostFallbackCount);
            lines.Add("- HasDockPanel: " + snapshot.HasDockPanel);
            lines.Add("- IsPanelVisible: " + snapshot.IsPanelVisible);
            lines.Add("- HasWebViewManager: " + snapshot.HasWebViewManager);
            lines.Add("- IsWebViewInitialized: " + snapshot.IsWebViewInitialized);
            lines.Add("- WebViewCreateCount: " + snapshot.WebViewCreateCount);
            lines.Add("- WebViewAttachCallCount: " + snapshot.WebViewAttachCallCount);
            lines.Add("- BrowserRecoveryCount: " + snapshot.BrowserRecoveryCount);
            lines.Add("- DocumentCloseCancelCount: " + snapshot.DocumentCloseCancelCount);
            lines.Add("- DocumentActivatedCancelCount: " + snapshot.DocumentActivatedCancelCount);
            lines.Add("- SelectionChangedEventCount: " + snapshot.SelectionChangedEventCount);
            lines.Add("- HostShutdownCancelCount: " + snapshot.HostShutdownCancelCount);
            lines.Add(string.Empty);
            lines.Add("## Result");
            lines.Add(string.Empty);

            var passed = snapshot.State == Moyu.Cdr.Shared.PluginState.Ready
                && snapshot.DocumentActivatedCancelCount >= count
                && snapshot.SelectionChangedEventCount >= count
                && snapshot.DocumentCloseCancelCount >= count
                && snapshot.HostShutdownCancelCount >= 1;
            lines.Add(passed ? "PASSED" : "FAILED");

            foreach (var line in lines)
            {
                Console.WriteLine(line);
            }

            if (!string.IsNullOrWhiteSpace(reportPath))
            {
                var directory = Path.GetDirectoryName(reportPath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllLines(reportPath, lines);
            }

            if (!passed)
            {
                throw new InvalidOperationException("Host event stress did not return expected stability counters.");
            }
        }

        private static async Task WaitUntilReadyAsync(PluginLifecycleManager lifecycleManager, TimeSpan timeout, int delayMs)
        {
            var deadline = DateTimeOffset.UtcNow.Add(timeout);
            var waitDelayMs = Math.Max(25, delayMs);

            while (DateTimeOffset.UtcNow < deadline)
            {
                if (lifecycleManager.GetStabilitySnapshot().State == Moyu.Cdr.Shared.PluginState.Ready)
                {
                    return;
                }

                await Task.Delay(waitDelayMs).ConfigureAwait(true);
            }
        }

        private static bool HasAutomationArgument(string[] args)
        {
            return HasPanelStressArgument(args)
                || Array.IndexOf(args, "--recovery-stress") >= 0
                || Array.IndexOf(args, "--document-close-stress") >= 0
                || Array.IndexOf(args, "--host-event-stress") >= 0;
        }

        private static IPluginConfigStore? CreateConfigStore(string[] args)
        {
            var dockHostMode = ReadArgumentValue(args, "--dock-host-mode");
            if (string.IsNullOrWhiteSpace(dockHostMode))
            {
                return null;
            }

            var normalized = dockHostMode!.Trim();
            if (!string.Equals(normalized, DockHostModes.Debug, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(normalized, DockHostModes.CorelDocker, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("--dock-host-mode must be Debug or CorelDocker.");
            }

            return new StaticConfigStore(new PluginConfig
            {
                DockHostMode = string.Equals(normalized, DockHostModes.CorelDocker, StringComparison.OrdinalIgnoreCase)
                    ? DockHostModes.CorelDocker
                    : DockHostModes.Debug
            });
        }

        private static bool HasPanelStressArgument(string[] args)
        {
            return Array.IndexOf(args, "--panel-stress") >= 0;
        }

        private static bool TryReadPanelStressCount(string[] args, out int count)
        {
            count = 0;
            var index = Array.IndexOf(args, "--panel-stress");
            if (index < 0)
            {
                return false;
            }

            count = 100;
            if (index + 1 < args.Length && int.TryParse(args[index + 1], out var parsed) && parsed > 0)
            {
                count = parsed;
            }

            return true;
        }

        private static bool TryReadDocumentCloseStressCount(string[] args, out int count)
        {
            count = 0;
            var index = Array.IndexOf(args, "--document-close-stress");
            if (index < 0)
            {
                return false;
            }

            count = 1;
            if (index + 1 < args.Length && int.TryParse(args[index + 1], out var parsed) && parsed > 0)
            {
                count = parsed;
            }

            return true;
        }

        private static bool TryReadRecoveryStressCount(string[] args, out int count)
        {
            count = 0;
            var index = Array.IndexOf(args, "--recovery-stress");
            if (index < 0)
            {
                return false;
            }

            count = 1;
            if (index + 1 < args.Length && int.TryParse(args[index + 1], out var parsed) && parsed > 0)
            {
                count = parsed;
            }

            return true;
        }

        private static bool TryReadHostEventStressCount(string[] args, out int count)
        {
            count = 0;
            var index = Array.IndexOf(args, "--host-event-stress");
            if (index < 0)
            {
                return false;
            }

            count = 1;
            if (index + 1 < args.Length && int.TryParse(args[index + 1], out var parsed) && parsed > 0)
            {
                count = parsed;
            }

            return true;
        }

        private static int ReadDelayMs(string[] args)
        {
            var index = Array.IndexOf(args, "--delay-ms");
            if (index >= 0 && index + 1 < args.Length && int.TryParse(args[index + 1], out var parsed) && parsed >= 0)
            {
                return parsed;
            }

            return 10;
        }

        private static string? ReadArgumentValue(string[] args, string name)
        {
            var index = Array.IndexOf(args, name);
            if (index >= 0 && index + 1 < args.Length)
            {
                return args[index + 1];
            }

            return null;
        }

        private static int ParseInt(string? raw, int fallback)
        {
            return int.TryParse(raw, out var value) && value > 0 ? value : fallback;
        }

        private sealed class StaticConfigStore : IPluginConfigStore
        {
            private readonly PluginConfig _config;

            public StaticConfigStore(PluginConfig config)
            {
                _config = config;
            }

            public PluginConfig Load()
            {
                return _config;
            }

            public bool Save(PluginConfig config)
            {
                return true;
            }
        }
    }
}
