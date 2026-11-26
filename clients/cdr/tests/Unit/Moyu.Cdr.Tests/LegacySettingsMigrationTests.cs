using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Infrastructure.Config;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class LegacySettingsMigrationTests
    {
        private string _root = null!;

        [TestInitialize]
        public void Setup()
        {
            _root = Path.Combine(Path.GetTempPath(), "moyu-migration-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TestCleanup]
        public void Cleanup()
        {
            // 只删本测试自建的临时目录，不碰用户真实配置。
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        private string LegacySettingsPath =>
            Path.Combine(_root, PluginPaths.LegacyProductDirectoryName, PluginPaths.ConfigDirectoryName, PluginPaths.SettingsFileName);

        private string NewSettingsPath =>
            Path.Combine(_root, PluginPaths.ProductDirectoryName, PluginPaths.ConfigDirectoryName, PluginPaths.SettingsFileName);

        [TestMethod]
        public void MigrationCopiesLegacySettingsAndKeepsLegacyFile()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LegacySettingsPath)!);
            File.WriteAllText(LegacySettingsPath, "{\"legacy\":true}");

            PluginPaths.MigrateLegacySettings(_root);

            Assert.IsTrue(File.Exists(NewSettingsPath));
            Assert.AreEqual("{\"legacy\":true}", File.ReadAllText(NewSettingsPath));
            Assert.IsTrue(File.Exists(LegacySettingsPath), "旧目录设置必须保留，不能删");
        }

        [TestMethod]
        public void MigrationDoesNotOverwriteExistingNewSettings()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LegacySettingsPath)!);
            File.WriteAllText(LegacySettingsPath, "{\"legacy\":true}");
            Directory.CreateDirectory(Path.GetDirectoryName(NewSettingsPath)!);
            File.WriteAllText(NewSettingsPath, "{\"new\":true}");

            PluginPaths.MigrateLegacySettings(_root);

            Assert.AreEqual("{\"new\":true}", File.ReadAllText(NewSettingsPath));
        }

        [TestMethod]
        public void MigrationWithoutLegacySettingsCreatesNothing()
        {
            PluginPaths.MigrateLegacySettings(_root);

            Assert.IsFalse(File.Exists(NewSettingsPath));
        }
    }
}