using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Tests.Support;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class ModuleBootstrapTests
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly DateTime Now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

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
        public void AppBaseDirectoryResolvesToInstallRootWhileOtherDirectoriesStayUnchanged()
        {
            var root = Path.Combine(Path.GetTempPath(), "moyu-layout-" + Guid.NewGuid().ToString("N"));
            Assert.AreEqual(
                Path.GetFullPath(root),
                ModuleLayout.ResolveInstallRoot(Path.Combine(root, "App")));
            Assert.AreEqual(
                Path.GetFullPath(root),
                ModuleLayout.ResolveInstallRoot(root));
            // CorelDRAW 的 AppDomain.BaseDirectory 是进程目录；Shell 必须按自己的
            // 程序集位置定位 <installRoot>\App\Moyu.Cdr.AddonShell.dll。
            Assert.AreEqual(
                Path.GetFullPath(root),
                ModuleLayout.ResolveInstallRootFromAssemblyPath(
                    Path.Combine(root, "App", "Moyu.Cdr.AddonShell.dll")));
        }

        [TestMethod]
        public void FirstInstallWritesRecordAndActiveAndAdoptsAfterMissingActive()
        {
            var root = NewRoot("first-install");
            var fixture = ModuleTestBootstrapPackage.Build(
                HostAssemblyPath,
                root,
                "module.test.bootstrap",
                "1.0.0",
                Now);
            var bootstrapper = CreateBootstrapper(fixture, root);

            var result = bootstrapper.Prepare(root, Now);
            Assert.AreEqual("1.0.0", result.Version);
            Assert.IsFalse(result.Adopted);
            var activePath = Path.Combine(root, "Addons", "Moyu.Cdr", "active.json");
            Assert.IsTrue(File.Exists(activePath));
            Assert.IsTrue(File.Exists(Path.Combine(result.VersionDirectory, "install-record.json")));
            Assert.IsTrue(File.Exists(Path.Combine(root, "Trust", "keyring-cache.json")));
            bootstrapper.ConfirmStartup(result, Now);

            // 模拟：文件/记录/缓存都已落盘，但 active 写入成功前进程退出。
            File.Delete(activePath);
            var retried = bootstrapper.Prepare(root, Now.AddMinutes(5));
            Assert.IsTrue(retried.Adopted);
            Assert.IsTrue(File.Exists(activePath));
            Assert.AreEqual("1.0.0", new ModuleActivationStore(root).ReadActive().Version);
        }

        [TestMethod]
        public void BadManifestSignatureIsRejectedBeforeAnyModuleOrActiveWrite()
        {
            var root = NewRoot("bad-signature");
            var fixture = ModuleTestBootstrapPackage.Build(
                HostAssemblyPath,
                root,
                "module.test.bootstrap.bad",
                "1.0.0",
                Now);
            var manifestPath = Path.Combine(fixture.BootstrapModuleDirectory, "module.manifest.json");
            var document = Serializer.DeserializeObject(File.ReadAllText(manifestPath, Utf8NoBom)) as IDictionary<string, object>;
            Assert.IsNotNull(document);
            document["signature"] = "A";
            File.WriteAllText(manifestPath, Serializer.Serialize(document), Utf8NoBom);
            var bootstrapper = CreateBootstrapper(fixture, root);

            Assert.ThrowsException<ModuleTrustException>(() => bootstrapper.Prepare(root, Now));
            Assert.IsFalse(Directory.Exists(Path.Combine(root, "Addons", "Moyu.Cdr", "modules", "module.test.bootstrap.bad")));
            Assert.IsFalse(File.Exists(Path.Combine(root, "Addons", "Moyu.Cdr", "active.json")));
        }

        [TestMethod]
        public void FailedNewVersionRecoversPreviousWithOldVersionWindow()
        {
            var root = NewRoot("startup-recovery");
            var fixture = ModuleTestBootstrapPackage.Build(
                HostAssemblyPath,
                root,
                "module.test.bootstrap",
                "1.0.0",
                Now);
            var versionsRoot = ModuleLayout.GetModulesRoot(root);
            var oldDirectory = Path.Combine(versionsRoot, "module.test.bootstrap", "1.0.0");
            Directory.CreateDirectory(oldDirectory);
            foreach (var file in Directory.GetFiles(fixture.ModuleDirectory))
            {
                File.Copy(file, Path.Combine(oldDirectory, Path.GetFileName(file)), true);
            }
            // 旧版本曾经 Ready：按 30 天窗口验旧包，而不是按新装 7 天。
            ModuleVersionStateStore.MarkReady(oldDirectory, "1.0.0", Now.AddDays(-40));

            var manifest = ModuleManifestCodec.Parse(File.ReadAllText(
                Path.Combine(oldDirectory, "module.manifest.json"), Utf8NoBom));
            var activation = new ModuleActivationStore(root);
            activation.WriteActive(new ModuleActivationRecord
            {
                ModuleKey = manifest.ModuleId,
                Version = "2.0.0",
                PreviousVersion = "1.0.0",
                KeyId = manifest.KeyId,
                ActivatedAt = Now,
                SignedAt = ParseUtc(manifest.SignedAt)
            });
            activation.BeginAttempt(new ModuleActivationAttempt
            {
                ModuleKey = manifest.ModuleId,
                Version = "2.0.0",
                PreviousVersion = "1.0.0",
                KeyId = manifest.KeyId,
                StartedAt = Now
            });

            var bootstrapper = CreateBootstrapper(fixture, root);
            var result = bootstrapper.Prepare(root, Now);
            Assert.IsTrue(result.RecoveredPrevious);
            Assert.AreEqual("1.0.0", result.Version);
            Assert.AreEqual("2.0.0", result.PreviousVersion);
            Assert.AreEqual("1.0.0", activation.ReadActive().Version);
            Assert.IsTrue(File.Exists(activation.FailurePath));
            Assert.AreEqual("1.0.0", activation.ReadAttempt().Version);
        }

        [TestMethod]
        public void CrashAfterActivationBeforeReadyLeavesAttemptForNextCleanStart()
        {
            var root = NewRoot("attempt-left");
            var fixture = ModuleTestBootstrapPackage.Build(
                HostAssemblyPath,
                root,
                "module.test.bootstrap.attempt",
                "1.0.0",
                Now);
            var bootstrapper = CreateBootstrapper(fixture, root);
            var result = bootstrapper.Prepare(root, Now);
            bootstrapper.RecordStartupFailure(result, "simulated process exit", Now);
            var activation = new ModuleActivationStore(root);
            var attempt = activation.ReadAttempt();
            Assert.IsNotNull(attempt);
            Assert.AreEqual("1.0.0", attempt.Version);

            // 下一次干净启动读取遗留 attempt；首装没有旧版，记录失败后重试同版本。
            // 这里显式清进程级闩锁，模拟 CorelDRAW 重启。
            ModuleStartupGate.ResetForTests();
            var retried = bootstrapper.Prepare(root, Now.AddMinutes(5));
            Assert.AreEqual("1.0.0", retried.Version);
            Assert.IsTrue(File.Exists(activation.FailurePath));
        }

        [TestMethod]
        public void StartupFailureLocksProcessUntilRestartAndClearRunningDoesNotUnlock()
        {
            ModuleStartupGate.MarkFailed("simulated host failure");
            Assert.IsTrue(ModuleStartupGate.IsLocked);
            Assert.AreEqual("simulated host failure", ModuleStartupGate.Reason);

            // 卸载/清理当前运行状态不是重启；闩锁必须保持。
            ModuleRuntimeGuard.ClearRunning();
            Assert.IsTrue(ModuleStartupGate.IsLocked);

            // 只有进程重启（测试里用 ResetForTests 模拟）才允许下一次 Prepare/回退。
            ModuleStartupGate.ResetForTests();
            Assert.IsFalse(ModuleStartupGate.IsLocked);
        }

        [TestMethod]
        public void PrepareIsBlockedAfterStartupFailureUntilRestart()
        {
            var root = NewRoot("startup-locked-prepare");
            var bootstrapper = new ModuleBootstrapper((_, __) => null);

            ModuleStartupGate.MarkFailed("simulated host failure");
            var error = Assert.ThrowsException<ModuleTrustException>(
                () => bootstrapper.Prepare(root, Now));

            Assert.AreEqual("MODULE_STARTUP_LOCKED_UNTIL_RESTART", error.Code);
            Assert.IsFalse(Directory.Exists(Path.Combine(
                root, "Addons", "Moyu.Cdr", "modules")));
            Assert.IsFalse(File.Exists(Path.Combine(
                root, "Addons", "Moyu.Cdr", "activation-attempt.json")));

            // 重启后闩锁清除，才允许下一次 Prepare 处理 attempt/回退。
            ModuleStartupGate.ResetForTests();
            Assert.IsFalse(ModuleStartupGate.IsLocked);
        }

        private static ModuleBootstrapper CreateBootstrapper(
            ModuleTestBootstrapFixture fixture,
            string root)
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
            var root = Path.Combine(Path.GetTempPath(), "moyu-bootstrap-" + name + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private static DateTime ParseUtc(string text)
        {
            return DateTime.SpecifyKind(
                DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
                DateTimeKind.Utc);
        }
    }
}
