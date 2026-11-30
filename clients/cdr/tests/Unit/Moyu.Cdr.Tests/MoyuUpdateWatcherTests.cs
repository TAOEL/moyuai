using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Releases;
using Moyu.Cdr.Host.Updates;

namespace Moyu.Cdr.Tests
{
    // T4-09/A+C：后台自动检查更新的纯逻辑测试。
    // 重点盯三件最容易出错的事：版本号按数字比、同一版本只提示一次、提示记录能落盘。
    [TestClass]
    public sealed class MoyuUpdateWatcherTests
    {
        [TestMethod]
        public void ShouldNotify_NewerVersion_ReturnsTrue()
        {
            Assert.IsTrue(MoyuUpdateWatcher.ShouldNotify("0.1.2", "0.1.3", null));
        }

        [TestMethod]
        public void ShouldNotify_SameVersion_ReturnsFalse()
        {
            Assert.IsFalse(MoyuUpdateWatcher.ShouldNotify("0.1.3", "0.1.3", null));
        }

        [TestMethod]
        public void ShouldNotify_OlderLatest_ReturnsFalse()
        {
            // 已撤回或回滚到旧版本时，不能提示用户“升级”到更低版本。
            Assert.IsFalse(MoyuUpdateWatcher.ShouldNotify("0.1.3", "0.1.2", null));
        }

        [TestMethod]
        public void ShouldNotify_AlreadyNotified_ReturnsFalse()
        {
            Assert.IsFalse(MoyuUpdateWatcher.ShouldNotify("0.1.2", "0.1.3", "0.1.3"));
        }

        [TestMethod]
        public void ShouldNotify_EarlierNotified_ReturnsTrue()
        {
            // 只压制“同一版本”，用户装完旧版本后仍要能收到下一版提示。
            Assert.IsTrue(MoyuUpdateWatcher.ShouldNotify("0.1.2", "0.1.3", "0.1.1"));
        }

        [TestMethod]
        public void CompareVersions_ComparesEachNumericSegment()
        {
            Assert.IsTrue(MoyuUpdateWatcher.CompareVersions("0.1.10", "0.1.9") > 0);
            Assert.IsTrue(MoyuUpdateWatcher.CompareVersions("0.2.0", "0.10.0") < 0);
            Assert.AreEqual(0, MoyuUpdateWatcher.CompareVersions("1.0", "1.0.0"));
        }

        [TestMethod]
        public void UpdateStateStore_RoundTripsNotifiedVersion()
        {
            var root = Path.Combine(Path.GetTempPath(), "moyu-update-notified-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var path = Path.Combine(root, "update-state.json");
                var store = new ReleaseUpdateStateStore(path);
                store.RecordNotifiedVersion("0.1.3");

                var reloaded = new ReleaseUpdateStateStore(path).Load();
                Assert.AreEqual("0.1.3", reloaded.LastNotifiedVersion);
            }
            finally
            {
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }

        [TestMethod]
        public void UpdateStateStore_MissingNotifiedVersion_IsNull()
        {
            var root = Path.Combine(Path.GetTempPath(), "moyu-update-notified-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var path = Path.Combine(root, "update-state.json");
                File.WriteAllText(path, "{\"schema\":\"moyu.release.update-state.v1\",\"highestSequence\":2}");

                var state = new ReleaseUpdateStateStore(path).Load();
                Assert.IsNull(state.LastNotifiedVersion);
                Assert.AreEqual(2, state.HighestSequence);
            }
            finally
            {
                try { Directory.Delete(root, true); } catch (IOException) { }
            }
        }
    }
}
