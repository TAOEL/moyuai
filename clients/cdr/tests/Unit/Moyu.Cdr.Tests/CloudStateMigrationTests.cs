using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Licensing;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class CloudStateMigrationTests
    {
        private string _root = null!;

        [TestInitialize]
        public void Setup()
        {
            _root = Path.Combine(Path.GetTempPath(), "moyu-cloud-migration-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TestCleanup]
        public void Cleanup()
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, true);
            }
        }

        [TestMethod]
        public void SessionMigrationCopiesLegacyStateAndKeepsLegacyFile()
        {
            var legacyPath = Path.Combine(_root, "legacy-session.dat");
            var targetPath = Path.Combine(_root, "session.dat");
            var legacyState = new CloudSessionState
            {
                UserId = "user-1",
                Email = "tester@example.test",
                AccessToken = "access-token",
                RefreshToken = "refresh-token",
                DeviceId = "device-1",
                LicenseId = "license-1",
                LicenseToken = "license-token",
                RevocationEpoch = 3,
                Entitlements = new List<CloudEntitlement>
                {
                    new CloudEntitlement { Key = "core.app", Value = true },
                    new CloudEntitlement { Key = "host.cdr", Value = true },
                },
            };
            WriteProtected(legacyPath, new JavaScriptSerializer().Serialize(legacyState),
                "DesignStudio.Cdr2024.CloudSession.v1");

            var store = new CloudSessionStore(targetPath, legacyPath);
            var loaded = store.Load();

            Assert.IsNotNull(loaded);
            Assert.AreEqual("access-token", loaded.AccessToken);
            Assert.AreEqual("device-1", loaded.DeviceId);
            Assert.AreEqual(3, loaded.RevocationEpoch);
            Assert.AreEqual(2, loaded.Entitlements.Count);
            Assert.IsTrue(File.Exists(targetPath), "迁移后必须生成新目录会话");
            Assert.IsTrue(File.Exists(legacyPath), "旧品牌会话必须保留，不能删");
        }

        [TestMethod]
        public void SessionMigrationDoesNotOverwriteExistingTarget()
        {
            var legacyPath = Path.Combine(_root, "legacy-session.dat");
            var targetPath = Path.Combine(_root, "session.dat");
            WriteProtected(targetPath, new JavaScriptSerializer().Serialize(new CloudSessionState
            {
                UserId = "new-user",
                AccessToken = "new-access",
            }), "Moyu.Cdr.CloudSession.v1");
            WriteProtected(legacyPath, new JavaScriptSerializer().Serialize(new CloudSessionState
            {
                UserId = "old-user",
                AccessToken = "old-access",
            }), "DesignStudio.Cdr2024.CloudSession.v1");

            var store = new CloudSessionStore(targetPath, legacyPath);
            var loaded = store.Load();

            Assert.IsNotNull(loaded);
            Assert.AreEqual("new-access", loaded.AccessToken);
        }

        [TestMethod]
        public void CorruptLegacySessionFallsBackWithoutThrowing()
        {
            var legacyPath = Path.Combine(_root, "legacy-session.dat");
            var targetPath = Path.Combine(_root, "session.dat");
            File.WriteAllBytes(legacyPath, new byte[] { 0x01, 0x02, 0x03 });

            var store = new CloudSessionStore(targetPath, legacyPath);

            Assert.IsNull(store.Load());
            Assert.IsTrue(File.Exists(legacyPath), "损坏的旧文件也必须保留");
        }

        [TestMethod]
        public void DeviceKeyMigrationKeepsTheSamePublicKey()
        {
            var legacyPath = Path.Combine(_root, "legacy-device-key.dat");
            var targetPath = Path.Combine(_root, "device-key.dat");
            using (var original = new RSACryptoServiceProvider(2048))
            {
                var document = new JavaScriptSerializer().Serialize(new Dictionary<string, string>
                {
                    { "PrivateKeyXml", original.ToXmlString(true) },
                });
                WriteProtected(legacyPath, document, "DesignStudio.Cdr2024.DeviceKey.v1");

                var store = new DeviceKeyStore(targetPath, legacyPath);
                var expected = StripPem(RsaPem.ToSubjectPublicKeyInfoPem(original.ExportParameters(false)));

                Assert.AreEqual(expected, store.PublicKeyBase64(), "迁移后必须沿用同一设备公钥，避免占用新设备名额");
                Assert.IsTrue(File.Exists(legacyPath), "旧设备密钥必须保留，不能删");
            }
        }

        [TestMethod]
        public void DeviceKeyWithoutLegacyFileCreatesNewKey()
        {
            var targetPath = Path.Combine(_root, "device-key.dat");
            var store = new DeviceKeyStore(targetPath, Path.Combine(_root, "missing-legacy.dat"));

            Assert.IsFalse(string.IsNullOrEmpty(store.PublicKeyBase64()));
            Assert.IsTrue(File.Exists(targetPath));
        }

        private static void WriteProtected(string path, string json, string entropy)
        {
            var protectedBytes = ProtectedData.Protect(
                Encoding.UTF8.GetBytes(json),
                Encoding.UTF8.GetBytes(entropy),
                DataProtectionScope.CurrentUser);
            File.WriteAllBytes(path, protectedBytes);
        }

        private static string StripPem(string pem)
        {
            var builder = new StringBuilder();
            foreach (var line in pem.Replace("\r", string.Empty).Split('\n'))
            {
                var trimmed = line.Trim();
                if (!trimmed.StartsWith("-----", StringComparison.Ordinal))
                {
                    builder.Append(trimmed);
                }
            }
            return builder.ToString();
        }
    }
}
