using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
    public sealed class ModuleBootstrapResult
    {
        public string InstallRoot { get; set; }
        public string ModuleKey { get; set; }
        public string Version { get; set; }
        public string VersionDirectory { get; set; }
        public string RelativeAssemblyPath { get; set; }
        public string KeyId { get; set; }
        public DateTime SignedAt { get; set; }
        public string PreviousVersion { get; set; }
        public bool Adopted { get; set; }
        public bool RecoveredPrevious { get; set; }
        public ModuleTrustStore Trust { get; set; }
    }

    public sealed class ModuleCompatibilityChecker
    {
        public const string CurrentHostVersion = "0.1.0";
        public const string CurrentBridgeVersion = "0.1.0";

        public static void Validate(ModuleManifestV1 manifest)
        {
            if (manifest == null || manifest.HostCompatibility == null)
            {
                throw new ModuleTrustException("MODULE_COMPATIBILITY_INVALID", "manifest compatibility is missing");
            }
            var compatibility = manifest.HostCompatibility;
            if (!string.Equals(compatibility.Host, "cdr", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(compatibility.Platform, "windows", StringComparison.OrdinalIgnoreCase))
            {
                throw new ModuleTrustException(
                    "MODULE_COMPATIBILITY_INVALID",
                    "module host/platform does not match CorelDRAW on Windows");
            }
            var arch = Environment.Is64BitProcess ? "x64" : "x86";
            if (!string.IsNullOrWhiteSpace(compatibility.Arch) &&
                !string.Equals(compatibility.Arch, arch, StringComparison.OrdinalIgnoreCase))
            {
                throw new ModuleTrustException(
                    "MODULE_COMPATIBILITY_INVALID",
                    "module architecture does not match the current host process");
            }
            if (ModuleVersionComparer.Compare(CurrentHostVersion, compatibility.MinHostVersion) < 0)
            {
                throw new ModuleTrustException(
                    "MODULE_COMPATIBILITY_INVALID",
                    "module requires a newer host version");
            }
            if (ModuleVersionComparer.Compare(CurrentBridgeVersion, compatibility.MinBridgeVersion) < 0)
            {
                throw new ModuleTrustException(
                    "MODULE_COMPATIBILITY_INVALID",
                    "module requires a newer bridge version");
            }
        }
    }

    // 首装/中断恢复/启动选择的唯一入口。调用方只提供“已验根签名的 keyring”
    // 结果；本类不接收任意 root 文件。所有网络和文件操作都在后台线程完成，
    // 返回后由 Shell 回到宿主 UI 线程加载程序集。
    public sealed class ModuleBootstrapper
    {
        public const string MainAssemblyRelativePath = "Moyu.Cdr.Host.dll";
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private readonly Func<bool, DateTime, ModuleKeyringCache.Result> _keyringProvider;

        public ModuleBootstrapper(Func<bool, DateTime, ModuleKeyringCache.Result> keyringProvider)
        {
            if (keyringProvider == null) throw new ArgumentNullException(nameof(keyringProvider));
            _keyringProvider = keyringProvider;
        }

        public ModuleBootstrapResult Prepare(string installRoot, DateTime now)
        {
            if (ModuleStartupGate.IsLocked)
            {
                // 当前进程已经失败过一次；attempt 和 failure 只能由下一次干净
                // 启动处理，进程内再次 Prepare 不得回退/重新加载。
                throw new ModuleTrustException(
                    "MODULE_STARTUP_LOCKED_UNTIL_RESTART",
                    "startup failed in this process; restart CorelDRAW before retrying");
            }
            if (string.IsNullOrWhiteSpace(installRoot)) throw Invalid("install root is required");
            var root = Path.GetFullPath(installRoot);
            var activation = new ModuleActivationStore(root);
            var active = activation.ReadActive();
            var attempt = activation.ReadAttempt();
            var recoveredFrom = (string)null;
            ModuleKeyringCache.Result recoveredKeyring = null;

            if (attempt != null)
            {
                if (active != null && string.Equals(attempt.Version, active.Version, StringComparison.Ordinal))
                {
                    var failedDirectory = GetVersionDirectory(root, attempt.ModuleKey, attempt.Version);
                    if (ModuleVersionStateStore.HasSuccessfulStart(failedDirectory))
                    {
                        // Ready 已落盘，但进程在清除 attempt 前退出；这不是失败。
                        activation.ClearAttempt();
                    }
                    else if (!string.IsNullOrWhiteSpace(attempt.PreviousVersion))
                    {
                        active = RecoverPrevious(
                            activation,
                            root,
                            attempt,
                            now,
                            out recoveredKeyring);
                        recoveredFrom = attempt.Version;
                    }
                    else
                    {
                        // 首装版本失败且没有旧版可退；记录现场，下一次干净启动重试同版本。
                        activation.WriteStartupFailure(
                            attempt.Version,
                            null,
                            "startup did not reach Ready before the process exited",
                            now);
                        activation.ClearAttempt();
                    }
                }
                else
                {
                    // attempt 与 active 不一致说明是更早的遗留文件；不能拿它回退当前 active。
                    activation.ClearAttempt();
                }
            }

            if (active == null)
            {
                return InstallFirst(root, activation, now);
            }

            var versionDirectory = GetVersionDirectory(root, active.ModuleKey, active.Version);
            if (!Directory.Exists(versionDirectory))
            {
                throw new ModuleTrustException(
                    "MODULE_ACTIVE_VERSION_MISSING",
                    "active.json points to a version directory that does not exist");
            }
            var manifest = ReadManifest(versionDirectory);
            if (!string.Equals(manifest.ModuleId, active.ModuleKey, StringComparison.Ordinal) ||
                !string.Equals(manifest.Version, active.Version, StringComparison.Ordinal) ||
                !string.Equals(manifest.KeyId, active.KeyId, StringComparison.Ordinal))
            {
                throw new ModuleTrustException(
                    "MODULE_ACTIVE_VERSION_MISMATCH",
                    "active.json does not match the installed module manifest");
            }

            var installedWindow = ModuleVersionStateStore.HasSuccessfulStart(versionDirectory);
            var keyring = recoveredKeyring ?? RefreshKeyring(installedWindow, now);
            ModuleRuntimeGuard.ObserveTrust(keyring.Trust);
            ModuleLoadGate.VerifyInstalledAssemblyWithTrust(
                versionDirectory,
                MainAssemblyRelativePath,
                keyring.Trust,
                now);
            ModuleCompatibilityChecker.Validate(manifest);

            activation.BeginAttempt(new ModuleActivationAttempt
            {
                ModuleKey = active.ModuleKey,
                Version = active.Version,
                PreviousVersion = active.PreviousVersion,
                KeyId = active.KeyId,
                StartedAt = now
            });
            ModuleRuntimeGuard.MarkRunning(active.ModuleKey, active.Version, active.KeyId, keyring.Trust);
            return new ModuleBootstrapResult
            {
                InstallRoot = root,
                ModuleKey = active.ModuleKey,
                Version = active.Version,
                VersionDirectory = versionDirectory,
                RelativeAssemblyPath = MainAssemblyRelativePath,
                KeyId = active.KeyId,
                SignedAt = ParseUtc(manifest.SignedAt, "manifest.signedAt"),
                PreviousVersion = recoveredFrom ?? active.PreviousVersion,
                RecoveredPrevious = recoveredFrom != null,
                Trust = keyring.Trust
            };
        }

        public void ConfirmStartup(ModuleBootstrapResult result, DateTime now)
        {
            if (result == null) throw Invalid("bootstrap result is required");
            var activation = new ModuleActivationStore(result.InstallRoot);
            // 先写 Ready，再清 attempt；进程在两步之间退出时，下一次会按 Ready
            // 已经成功处理，不会误回退。
            ModuleVersionStateStore.MarkReady(result.VersionDirectory, result.Version, now);
            activation.ClearAttempt();
            ModuleRuntimeGuard.MarkRunning(result.ModuleKey, result.Version, result.KeyId, result.Trust);
            // 运行中刷新沿用同一个 provider，确保刷新失败时只保留旧状态，
            // 不会因为网络错误把业务命令全部拒绝。
            ModuleRuntimeGuard.SetTrustRefresh(
                () => RefreshKeyring(true, TrustedClock.UtcNow).Trust);
        }

        public void RecordStartupFailure(ModuleBootstrapResult result, string reason, DateTime now)
        {
            ModuleStartupGate.MarkFailed(reason);
            if (result == null) return;
            var activation = new ModuleActivationStore(result.InstallRoot);
            activation.WriteStartupFailure(result.Version, result.PreviousVersion, reason, now);
            ModuleRuntimeGuard.ClearRunning();
            // attempt 故意保留：下一次干净启动据此回退到 previousVersion。
        }

        private ModuleBootstrapResult InstallFirst(
            string root,
            ModuleActivationStore activation,
            DateTime now)
        {
            var bootstrapRoot = ModuleLayout.GetBootstrapModuleRoot(root);
            var manifestPath = Path.Combine(bootstrapRoot, "module.manifest.json");
            var packagePath = Path.Combine(bootstrapRoot, "package.zip");
            if (!File.Exists(manifestPath) || !File.Exists(packagePath))
            {
                throw new ModuleTrustException(
                    "MODULE_BOOTSTRAP_PAYLOAD_MISSING",
                    "first install payload is missing module.manifest.json or package.zip");
            }
            var manifestJson = File.ReadAllText(manifestPath, Utf8NoBom);
            var manifest = ModuleManifestCodec.Parse(manifestJson);
            var packageBytes = File.ReadAllBytes(packagePath);
            var keyring = RefreshKeyring(false, now);
            ModuleRuntimeGuard.ObserveTrust(keyring.Trust);

            // 先验 keyring/签名包/hash/兼容性，再解包写盘。
            keyring.Trust.Verify(manifest, packageBytes, now, ModuleVerificationPurpose.NewInstall);
            ModuleCompatibilityChecker.Validate(manifest);

            var modulesRoot = ModuleLayout.GetModulesRoot(root);
            var target = GetVersionDirectory(root, manifest.ModuleId, manifest.Version);
            var adopted = Directory.Exists(target);
            if (adopted)
            {
                // 文件已落盘、active 未写入的中断现场：只收养，不重装/覆盖。
                ModuleLoadGate.VerifyInstalledAssemblyWithTrust(
                    target,
                    MainAssemblyRelativePath,
                    keyring.Trust,
                    now);
            }
            else
            {
                var install = ModuleInstaller.Install(
                    new DownloadedModulePackage
                    {
                        Bytes = packageBytes,
                        Manifest = manifest,
                        ManifestJson = manifestJson
                    },
                    modulesRoot,
                    _ => false,
                    now);
                target = install.InstallDirectory;
                ModuleLoadGate.VerifyInstalledAssemblyWithTrust(
                    target,
                    MainAssemblyRelativePath,
                    keyring.Trust,
                    now);
            }

            var cachePath = ModuleLayout.GetKeyringCachePath(root);
            if (!File.Exists(cachePath))
            {
                throw new ModuleTrustException(
                    "MODULE_KEYRING_CACHE_MISSING",
                    "keyring cache must be durable before active.json is written");
            }

            var signedAt = ParseUtc(manifest.SignedAt, "manifest.signedAt");
            var record = new ModuleActivationRecord
            {
                ModuleKey = manifest.ModuleId,
                Version = manifest.Version,
                PreviousVersion = null,
                KeyId = manifest.KeyId,
                ActivatedAt = now,
                SignedAt = signedAt
            };
            // attempt 先写、active 最后写：两个写之间崩溃时，下一次会重走收养，
            // 不会把“未完成安装”当成可启动版本。
            activation.BeginAttempt(new ModuleActivationAttempt
            {
                ModuleKey = record.ModuleKey,
                Version = record.Version,
                PreviousVersion = null,
                KeyId = record.KeyId,
                StartedAt = now
            });
            activation.WriteActive(record);
            ModuleRuntimeGuard.MarkRunning(record.ModuleKey, record.Version, record.KeyId, keyring.Trust);
            return new ModuleBootstrapResult
            {
                InstallRoot = root,
                ModuleKey = record.ModuleKey,
                Version = record.Version,
                VersionDirectory = target,
                RelativeAssemblyPath = MainAssemblyRelativePath,
                KeyId = record.KeyId,
                SignedAt = signedAt,
                Adopted = adopted,
                Trust = keyring.Trust
            };
        }

        private ModuleActivationRecord RecoverPrevious(
            ModuleActivationStore activation,
            string root,
            ModuleActivationAttempt attempt,
            DateTime now,
            out ModuleKeyringCache.Result verifiedKeyring)
        {
            var previousDirectory = GetVersionDirectory(root, attempt.ModuleKey, attempt.PreviousVersion);
            if (!Directory.Exists(previousDirectory))
            {
                throw new ModuleTrustException(
                    "MODULE_STARTUP_RECOVERY_UNAVAILABLE",
                    "previous version directory is missing; cannot recover after startup failure");
            }
            var previousManifest = ReadManifest(previousDirectory);
            // 先用当前可信 keyring 验旧包和落盘文件，验签失败绝不切 active。
            var previousWindow = ModuleVersionStateStore.HasSuccessfulStart(previousDirectory);
            var keyring = RefreshKeyring(previousWindow, now);
            ModuleLoadGate.VerifyInstalledAssemblyWithTrust(
                previousDirectory,
                MainAssemblyRelativePath,
                keyring.Trust,
                now);
            verifiedKeyring = keyring;

            var record = new ModuleActivationRecord
            {
                ModuleKey = previousManifest.ModuleId,
                Version = previousManifest.Version,
                PreviousVersion = null,
                KeyId = previousManifest.KeyId,
                ActivatedAt = now,
                SignedAt = ParseUtc(previousManifest.SignedAt, "manifest.signedAt")
            };
            activation.WriteStartupFailure(
                attempt.Version,
                attempt.PreviousVersion,
                "startup did not reach Ready before the process exited",
                now);
            // 验签通过后才切回旧版并清 attempt；这样坏旧包不会覆盖 active。
            activation.WriteActive(record);
            activation.ClearAttempt();
            return record;
        }

        private ModuleKeyringCache.Result RefreshKeyring(bool installed, DateTime now)
        {
            var result = _keyringProvider(installed, now);
            if (result == null || result.Trust == null)
            {
                throw new ModuleTrustException(
                    "MODULE_TRUST_NOT_CONFIGURED",
                    "keyring provider returned no trust store");
            }
            ModuleRuntimeGuard.ObserveTrust(result.Trust);
            return result;
        }

        private static ModuleManifestV1 ReadManifest(string versionDirectory)
        {
            var path = Path.Combine(versionDirectory, "module.manifest.json");
            if (!File.Exists(path))
            {
                throw new ModuleTrustException("MODULE_MANIFEST_INVALID", "module.manifest.json is missing");
            }
            return ModuleManifestCodec.Parse(File.ReadAllText(path, Utf8NoBom));
        }

        private static string GetVersionDirectory(string installRoot, string moduleKey, string version)
        {
            return Path.Combine(ModuleLayout.GetModulesRoot(installRoot), moduleKey, version);
        }

        private static DateTime ParseUtc(string text, string label)
        {
            if (string.IsNullOrWhiteSpace(text) ||
                !DateTime.TryParse(
                    text,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out var parsed))
            {
                throw new ModuleTrustException("MODULE_MANIFEST_INVALID", label + " must be a UTC date");
            }
            return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        }

        private static ModuleTrustException Invalid(string message)
        {
            return new ModuleTrustException("MODULE_BOOTSTRAP_INVALID", message);
        }
    }
}
