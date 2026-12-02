using System;
using System.Collections.Generic;
using System.IO;

namespace Moyu.Cdr.Cloud.Modules
{
    public sealed class ModuleUpdateCandidate
    {
        public string ModuleKey { get; set; }
        public string CurrentVersion { get; set; }
        public string AvailableVersion { get; set; }
        public CloudModuleRelease Release { get; set; }
    }

    public sealed class ModuleUpdateResult
    {
        public string ModuleKey { get; set; }
        public string PreviousVersion { get; set; }
        public string NewVersion { get; set; }
        public string VersionDirectory { get; set; }
        public bool AdoptedExistingFiles { get; set; }
        public bool RequiresRestart { get; set; }
    }

    // “用户确认后更新”的云端落地层。它只负责选版本、下载、验签、安装和
    // 把 active 指向待重启的新版本；不启动新 Host，也不覆盖当前运行版本。
    public static class ModuleUpdateService
    {
        public static ModuleUpdateCandidate FindUpdate(
            IList<CloudModuleInfo> modules,
            string moduleKey,
            string currentVersion)
        {
            if (modules == null || string.IsNullOrWhiteSpace(moduleKey)) return null;
            CloudModuleInfo match = null;
            foreach (var module in modules)
            {
                if (module != null && string.Equals(module.Key, moduleKey, StringComparison.Ordinal))
                {
                    match = module;
                    break;
                }
            }
            if (match == null || match.LatestRelease == null) return null;
            var release = match.LatestRelease;
            if (string.IsNullOrWhiteSpace(release.Version) ||
                ModuleVersionComparer.Compare(release.Version, currentVersion) <= 0)
            {
                return null;
            }
            return new ModuleUpdateCandidate
            {
                ModuleKey = moduleKey,
                CurrentVersion = currentVersion,
                AvailableVersion = release.Version,
                Release = release
            };
        }

        // UI 取消/关闭确认框时返回 null，且不调用 install；调用方只把
        // MessageBox 的“是”映射成 confirm=true。
        public static ModuleUpdateResult InstallAfterConfirmation(
            ModuleUpdateCandidate candidate,
            Func<ModuleUpdateCandidate, bool> confirm,
            Func<ModuleUpdateCandidate, ModuleUpdateResult> install)
        {
            if (candidate == null) return null;
            if (confirm == null) throw new ModuleTrustException(
                "MODULE_INSTALL_INVALID",
                "update confirmation callback is required");
            if (!confirm(candidate)) return null;
            if (install == null) throw new ModuleTrustException(
                "MODULE_INSTALL_INVALID",
                "update install callback is required");
            return install(candidate);
        }

        public static ModuleUpdateResult DownloadAndInstall(
            CloudApiClient client,
            string accessToken,
            CloudModuleRelease release,
            string installRoot,
            DateTime now,
            ModuleTrustStore trust)
        {
            if (trust == null)
            {
                throw new ModuleTrustException("MODULE_TRUST_NOT_CONFIGURED", "update requires a verified keyring");
            }
            var package = ModuleDownloader.Download(client, accessToken, release, trust, now);
            return InstallVerified(package, installRoot, now, trust);
        }

        // 供已下载、已验签的测试包和未来安装入口复用；active 最后写。
        public static ModuleUpdateResult InstallVerified(
            DownloadedModulePackage package,
            string installRoot,
            DateTime now,
            ModuleTrustStore trust)
        {
            if (package == null || package.Bytes == null || package.Manifest == null)
            {
                throw new ModuleTrustException("MODULE_INSTALL_INVALID", "verified update package is required");
            }
            if (string.IsNullOrWhiteSpace(installRoot))
            {
                throw new ModuleTrustException("MODULE_INSTALL_INVALID", "install root is required");
            }
            if (trust == null)
            {
                throw new ModuleTrustException("MODULE_TRUST_NOT_CONFIGURED", "update requires a verified keyring");
            }

            var root = Path.GetFullPath(installRoot);
            var manifest = package.Manifest;
            var active = new ModuleActivationStore(root).ReadActive();
            if (active == null)
            {
                throw new ModuleTrustException(
                    "MODULE_ACTIVE_VERSION_MISSING",
                    "update requires an existing active version");
            }
            if (!string.Equals(active.ModuleKey, manifest.ModuleId, StringComparison.Ordinal))
            {
                throw new ModuleTrustException(
                    "MODULE_ACTIVE_VERSION_MISMATCH",
                    "update module does not match the active module");
            }
            if (ModuleVersionComparer.Compare(manifest.Version, active.Version) <= 0)
            {
                throw new ModuleTrustException(
                    "MODULE_VERSION_ROLLBACK",
                    "update version must be greater than the active version");
            }

            trust.Verify(manifest, package.Bytes, now, ModuleVerificationPurpose.NewInstall);
            ModuleCompatibilityChecker.Validate(manifest);

            var modulesRoot = ModuleLayout.GetModulesRoot(root);
            var target = Path.Combine(modulesRoot, manifest.ModuleId, manifest.Version);
            var adopted = Directory.Exists(target);
            if (adopted)
            {
                // 上次更新在写 active 前中断：先确认已有目录就是这次下载的同一个
                // 制品，避免“版本号相同但内容不同”的旧目录被静默收养。
                var targetManifest = ModuleManifestCodec.Parse(File.ReadAllText(
                    Path.Combine(target, "module.manifest.json"),
                    new System.Text.UTF8Encoding(false)));
                if (!string.Equals(targetManifest.PackageHash, manifest.PackageHash, StringComparison.OrdinalIgnoreCase) ||
                    targetManifest.PackageSize != manifest.PackageSize)
                {
                    throw new ModuleTrustException(
                        "MODULE_RELEASE_MISMATCH",
                        "existing update directory does not match the downloaded package");
                }
                ModuleLoadGate.VerifyInstalledAssemblyWithTrust(
                    target,
                    ModuleBootstrapper.MainAssemblyRelativePath,
                    trust,
                    now);
            }
            else
            {
                var install = ModuleInstaller.Install(
                    package,
                    modulesRoot,
                    _ => false,
                    now,
                    active.Version);
                target = install.InstallDirectory;
                ModuleLoadGate.VerifyInstalledAssemblyWithTrust(
                    target,
                    ModuleBootstrapper.MainAssemblyRelativePath,
                    trust,
                    now);
            }

            var cachePath = ModuleLayout.GetKeyringCachePath(root);
            if (!File.Exists(cachePath))
            {
                throw new ModuleTrustException(
                    "MODULE_KEYRING_CACHE_MISSING",
                    "keyring cache must be durable before active.json is switched to the new version");
            }

            var record = new ModuleActivationRecord
            {
                ModuleKey = manifest.ModuleId,
                Version = manifest.Version,
                PreviousVersion = active.Version,
                KeyId = manifest.KeyId,
                ActivatedAt = now,
                SignedAt = ParseUtc(manifest.SignedAt)
            };
            // 这里故意不写 activation-attempt：新版本还没有启动过。下一次启动
            // 由 ModuleBootstrapper 写 attempt；若启动失败，再按 previous 回退。
            new ModuleActivationStore(root).WriteActive(record);
            // 当前进程仍运行旧版本；只观察吊销，不把 running 切到新版本。
            ModuleRuntimeGuard.ObserveTrust(trust);
            return new ModuleUpdateResult
            {
                ModuleKey = manifest.ModuleId,
                PreviousVersion = active.Version,
                NewVersion = manifest.Version,
                VersionDirectory = target,
                AdoptedExistingFiles = adopted,
                RequiresRestart = true
            };
        }

        private static DateTime ParseUtc(string text)
        {
            return DateTime.ParseExact(
                text,
                "yyyy-MM-dd'T'HH:mm:ss'Z'",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
        }
    }
}
