using System;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class ReleaseUpdateStateStoreTests
    {
        [TestMethod]
        public void StateIsPersistedAtomicallyAndSequenceNeverDecreases()
        {
            var root = Path.Combine(Path.GetTempPath(), "moyu-t4-08-state-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var path = Path.Combine(root, "update-state.json");
                var store = new ReleaseUpdateStateStore(path);
                var now = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);

                store.RecordCheck(new ReleaseUpdateCheck
                {
                    Status = ReleaseUpdateStatus.Available,
                    ReleaseSequence = 7,
                    CheckedAt = now
                });
                store.RecordSkippedVersion("0.3.0");
                store.RecordPendingInstaller(Path.Combine(root, "setup.exe"));
                store.RecordCheck(new ReleaseUpdateCheck
                {
                    Status = ReleaseUpdateStatus.UpToDate,
                    ReleaseSequence = 3,
                    CheckedAt = now.AddHours(1)
                });

                var loaded = store.Load();
                Assert.AreEqual("2026-11-30T01:00:00Z", loaded.LastCheckedAt);
                Assert.AreEqual("0.3.0", loaded.SkippedVersion);
                Assert.AreEqual(Path.Combine(root, "setup.exe"), loaded.PendingInstallerPath);
                Assert.AreEqual(7L, loaded.HighestSequence);
                Assert.IsTrue(File.Exists(path));
                Assert.AreEqual(0, Directory.GetFiles(root, "*.tmp-*").Length);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void CorruptStateFallsBackToEmptyAndCanBeOverwritten()
        {
            var root = Path.Combine(Path.GetTempPath(), "moyu-t4-08-state-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var path = Path.Combine(root, "update-state.json");
                File.WriteAllText(path, "{not-json", Encoding.UTF8);
                var store = new ReleaseUpdateStateStore(path);
                var loaded = store.Load();
                Assert.IsNull(loaded.LastCheckedAt);

                store.RecordFailure(
                    new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc),
                    "RELEASE_METADATA_EXPIRED",
                    "expired");
                var after = store.Load();
                Assert.AreEqual("RELEASE_METADATA_EXPIRED", after.LastFailureCode);
                Assert.IsTrue(File.Exists(path));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void MissingStateReturnsDefaults()
        {
            var store = new ReleaseUpdateStateStore(
                Path.Combine(Path.GetTempPath(), "moyu-t4-08-missing-" + Guid.NewGuid().ToString("N") + ".json"));
            var state = store.Load();
            Assert.IsNull(state.LastCheckedAt);
            Assert.IsFalse(store.IsSkipped("0.2.0"));
        }
    }
}
