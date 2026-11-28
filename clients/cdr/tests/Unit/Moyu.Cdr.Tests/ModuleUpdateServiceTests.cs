using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Tests.Support;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class ModuleUpdateServiceTests
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly DateTime Now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
        private const string ModuleKey = "module.test.update";

        [TestInitialize]
        public void ResetProcessState()
        {
            ModuleStartupGate.ResetForTests();
            ModuleRuntimeGuard.ResetForTests();
        }

        [TestCleanup]
        public void ClearProcessState()
        {
            ModuleStartupGate.ResetForTests();
            ModuleRuntimeGuard.ResetForTests();
        }

        [TestMethod]
        public void FindUpdateOnlyReturnsHigherVersion()
        {
            var modules = new List<CloudModuleInfo>
            {
                new CloudModuleInfo
                {
                    Key = ModuleKey,
                    LatestRelease = new CloudModuleRelease { Version = "1.1.0" }
                }
            };
            Assert.AreEqual(
                "1.1.0",
                ModuleUpdateService.FindUpdate(modules, ModuleKey, "1.0.0").AvailableVersion);
            Assert.IsNull(ModuleUpdateService.FindUpdate(modules, ModuleKey, "1.1.0"));
            Assert.IsNull(ModuleUpdateService.FindUpdate(modules, "module.test.other", "1.0.0"));
        }

        [TestMethod]
        public void CancelConfirmationDoesNotDownloadOrChangeModuleState()
        {
            var root = NewRoot("update-cancel");
            var fixture = ModuleTestPackage.Build(
                HostAssemblyPath,
                null,
                Path.Combine(root, "Addons", "Moyu.Cdr"),
                ModuleKey,
                "1.0.0",
                Now,
                "Moyu.Cdr.Host.dll",
                null);
            var manifest = ModuleManifestCodec.Parse(File.ReadAllText(
                Path.Combine(fixture.InstallDirectory, "module.manifest.json"), Utf8NoBom));
            var activation = new ModuleActivationStore(root);
            activation.WriteActive(new ModuleActivationRecord
            {
                ModuleKey = ModuleKey,
                Version = "1.0.0",
                PreviousVersion = null,
                KeyId = manifest.KeyId,
                ActivatedAt = Now,
                SignedAt = ParseUtc(manifest.SignedAt)
            });
            var activePath = Path.Combine(root, "Addons", "Moyu.Cdr", "active.json");
            var before = File.ReadAllBytes(activePath);
            var candidate = new ModuleUpdateCandidate
            {
                ModuleKey = ModuleKey,
                CurrentVersion = "1.0.0",
                AvailableVersion = "1.1.0",
                Release = new CloudModuleRelease { Version = "1.1.0" }
            };
            var downloadCalls = 0;

            var result = ModuleUpdateService.InstallAfterConfirmation(
                candidate,
                _ => false,
                _ =>
                {
                    downloadCalls++;
                    throw new InvalidOperationException("install must not run after cancel");
                });

            Assert.IsNull(result);
            Assert.AreEqual(0, downloadCalls);
            CollectionAssert.AreEqual(before, File.ReadAllBytes(activePath));
            Assert.AreEqual("1.0.0", activation.ReadActive().Version);
            Assert.IsFalse(File.Exists(activation.AttemptPath));
            Assert.IsFalse(Directory.Exists(Path.Combine(
                ModuleLayout.GetModulesRoot(root), ModuleKey, "1.1.0")));
        }

        [TestMethod]
        public void ConfirmedUpdateSwitchesActiveLastAndWaitsForRestart()
        {
            var oldRoot = NewRoot("update-old");
            var oldFixture = ModuleTestPackage.Build(
                HostAssemblyPath,
                null,
                Path.Combine(oldRoot, "Addons", "Moyu.Cdr"),
                ModuleKey,
                "1.0.0",
                Now,
                "Moyu.Cdr.Host.dll",
                null);
            var oldDirectory = oldFixture.InstallDirectory;
            ModuleVersionStateStore.MarkReady(oldDirectory, "1.0.0", Now.AddDays(-1));
            var manifest = ModuleManifestCodec.Parse(File.ReadAllText(
                Path.Combine(oldDirectory, "module.manifest.json"), Utf8NoBom));
            var activation = new ModuleActivationStore(oldRoot);
            activation.WriteActive(new ModuleActivationRecord
            {
                ModuleKey = ModuleKey,
                Version = "1.0.0",
                PreviousVersion = null,
                KeyId = manifest.KeyId,
                ActivatedAt = Now,
                SignedAt = ParseUtc(manifest.SignedAt)
            });
            var updatedRoot = NewRoot("update-new");
            var newFixture = ModuleTestPackage.Build(
                HostAssemblyPath,
                null,
                updatedRoot,
                ModuleKey,
                "1.1.0",
                Now,
                "Moyu.Cdr.Host.dll",
                null,
                packageKey: oldFixture.Key,
                install: false);
            var trust = ModuleTestTrust.Create(oldFixture.KeyringPath, oldFixture.RootKeysPath, Now);
            ModuleRuntimeGuard.MarkRunning(ModuleKey, "1.0.0", manifest.KeyId, trust);
            var cachePath = ModuleLayout.GetKeyringCachePath(oldRoot);
            ModuleTestTrust.SaveAndLoadCache(
                cachePath,
                File.ReadAllText(oldFixture.KeyringPath, Utf8NoBom),
                oldFixture.RootKeysPath,
                Now);

            var package = new DownloadedModulePackage
            {
                Bytes = newFixture.PackageBytes,
                Manifest = ModuleManifestCodec.Parse(newFixture.ManifestJson),
                ManifestJson = newFixture.ManifestJson
            };
            var result = ModuleUpdateService.InstallVerified(package, oldRoot, Now, trust);

            Assert.AreEqual("1.0.0", result.PreviousVersion);
            Assert.AreEqual("1.1.0", result.NewVersion);
            Assert.IsTrue(result.RequiresRestart);
            Assert.IsFalse(File.Exists(activation.AttemptPath));
            Assert.AreEqual("1.1.0", activation.ReadActive().Version);
            Assert.AreEqual("1.0.0", activation.ReadActive().PreviousVersion);
            // 当前进程仍运行旧版本，不能因为 active 已指向新版本就改 running。
            Assert.AreEqual("1.0.0", ModuleRuntimeGuard.CurrentVersion);
            Assert.IsFalse(ModuleVersionStateStore.HasSuccessfulStart(
                Path.Combine(ModuleLayout.GetModulesRoot(oldRoot), ModuleKey, "1.1.0")));

            var bootstrapper = CreateBootstrapper(oldRoot, oldFixture);
            var prepared = bootstrapper.Prepare(oldRoot, Now.AddMinutes(1));
            Assert.AreEqual("1.1.0", prepared.Version);
            Assert.IsFalse(prepared.RecoveredPrevious);
            Assert.AreEqual("1.1.0", activation.ReadAttempt().Version);

            // 新版本启动失败：下一次干净启动先验旧包，再切回旧版。
            bootstrapper.RecordStartupFailure(prepared, "simulated startup failure", Now.AddMinutes(2));
            // 显式清进程级闩锁，模拟 CorelDRAW 重启。
            ModuleStartupGate.ResetForTests();
            var recovered = bootstrapper.Prepare(oldRoot, Now.AddMinutes(5));
            Assert.IsTrue(recovered.RecoveredPrevious);
            Assert.AreEqual("1.0.0", recovered.Version);
            Assert.AreEqual("1.0.0", activation.ReadActive().Version);
            ModuleRuntimeGuard.ClearRunning();
        }

        [TestMethod]
        public void FailedOldPackageVerificationDoesNotSwitchActiveOrClearAttempt()
        {
            var root = NewRoot("update-bad-old");
            var fixture = ModuleTestPackage.Build(
                HostAssemblyPath,
                null,
                Path.Combine(root, "Addons", "Moyu.Cdr"),
                ModuleKey,
                "1.0.0",
                Now,
                "Moyu.Cdr.Host.dll",
                null);
            var oldDirectory = fixture.InstallDirectory;
            ModuleVersionStateStore.MarkReady(oldDirectory, "1.0.0", Now.AddDays(-1));
            var manifest = ModuleManifestCodec.Parse(File.ReadAllText(
                Path.Combine(oldDirectory, "module.manifest.json"), Utf8NoBom));
            var activation = new ModuleActivationStore(root);
            var badRecord = new ModuleActivationRecord
            {
                ModuleKey = ModuleKey,
                Version = "2.0.0",
                PreviousVersion = "1.0.0",
                KeyId = manifest.KeyId,
                ActivatedAt = Now,
                SignedAt = ParseUtc(manifest.SignedAt)
            };
            activation.WriteActive(badRecord);
            activation.BeginAttempt(new ModuleActivationAttempt
            {
                ModuleKey = ModuleKey,
                Version = "2.0.0",
                PreviousVersion = "1.0.0",
                KeyId = manifest.KeyId,
                StartedAt = Now
            });
            var cachePath = ModuleLayout.GetKeyringCachePath(root);
            ModuleTestTrust.SaveAndLoadCache(
                cachePath,
                File.ReadAllText(fixture.KeyringPath, Utf8NoBom),
                fixture.RootKeysPath,
                Now);
            // 篡改旧版主程序集，模拟“旧包验签失败”。
            var assembly = Path.Combine(oldDirectory, "Moyu.Cdr.Host.dll");
            File.AppendAllText(assembly, "tampered");

            var bootstrapper = CreateBootstrapper(root, fixture);
            Assert.ThrowsException<ModuleTrustException>(
                () => bootstrapper.Prepare(root, Now.AddMinutes(1)));
            // 验签发生在写 active/清 attempt 之前，因此两者都保持原样。
            Assert.AreEqual("2.0.0", activation.ReadActive().Version);
            Assert.IsNotNull(activation.ReadAttempt());
            Assert.IsFalse(File.Exists(activation.FailurePath));
            ModuleRuntimeGuard.ClearRunning();
        }

        private static ModuleBootstrapper CreateBootstrapper(
            string root,
            ModuleTestPackageFixture fixture)
        {
            var cachePath = ModuleLayout.GetKeyringCachePath(root);
            var keyringJson = File.ReadAllText(fixture.KeyringPath, Utf8NoBom);
            return new ModuleBootstrapper((installed, now) =>
                ModuleTestTrust.SaveAndLoadCache(
                    cachePath,
                    keyringJson,
                    fixture.RootKeysPath,
                    now));
        }

        private static string HostAssemblyPath
        {
            get
            {
                var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Moyu.Cdr.Host.dll");
                if (!File.Exists(path)) throw new FileNotFoundException("test Host assembly is missing", path);
                return path;
            }
        }

        private static string NewRoot(string name)
        {
            var root = Path.Combine(Path.GetTempPath(), "moyu-update-" + name + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private static DateTime ParseUtc(string text)
        {
            return DateTime.SpecifyKind(
                DateTime.Parse(text, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AdjustToUniversal |
                    System.Globalization.DateTimeStyles.AssumeUniversal),
                DateTimeKind.Utc);
        }
    }
}
