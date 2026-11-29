using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.Tests
{
    /*
     * T4-08 验收补充：Manifest 输入验证。
     *
     * 与服务端共用同一份黑名单基准 tests/fixtures/release-input-validation-v1.json：
     * 任何一端增删危险扩展名，都必须同步改 fixture，否则两端测试都会红。
     * 这样“服务端拒绝、客户端放行”的差异不会只在人眼 review 时才被发现。
     */
    [TestClass]
    public sealed class ManifestInputValidationTests
    {
        private static IDictionary<string, object> ReadValidationFixture()
        {
            var path = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "TestData",
                "release-input-validation-v1.json");
            Assert.IsTrue(File.Exists(path), "missing fixture: " + path);
            return (IDictionary<string, object>)new JavaScriptSerializer()
                .DeserializeObject(File.ReadAllText(path, Encoding.UTF8));
        }

        private static IDictionary<string, object> ReadManifestFixture()
        {
            var path = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "TestData",
                "release-signature-v1.json");
            Assert.IsTrue(File.Exists(path), "missing fixture: " + path);
            var fixture = (IDictionary<string, object>)new JavaScriptSerializer()
                .DeserializeObject(File.ReadAllText(path, Encoding.UTF8));
            return (IDictionary<string, object>)fixture["manifest"];
        }

        private static void AssertManifestInvalid(Action action)
        {
            try
            {
                action();
                Assert.Fail("expected ReleaseContractException");
            }
            catch (ReleaseContractException exception)
            {
                Assert.AreEqual("PACKAGE_MANIFEST_INVALID", exception.Code);
            }
        }

        [TestMethod]
        public void DangerousExtensionBaselineIsSharedWithServer()
        {
            var fixture = ReadValidationFixture();
            Assert.AreEqual("moyu.release.input-validation.v1", (string)fixture["schema"]);
            var extensions = (object[])fixture["dangerousExtensions"];
            Assert.IsTrue(extensions.Length > 0, "fixture must list at least one dangerous extension");
            // 基准必须显式包含本轮补齐的两项，防止有人把 fixture 改回去“让测试变绿”。
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in extensions) listed.Add((string)item);
            Assert.IsTrue(listed.Contains(".msi"), "baseline must include .msi");
            Assert.IsTrue(listed.Contains(".msp"), "baseline must include .msp");
        }

        [TestMethod]
        public void RejectsEveryDangerousExtensionFromSharedFixture()
        {
            var extensions = (object[])ReadValidationFixture()["dangerousExtensions"];
            foreach (var item in extensions)
            {
                var extension = (string)item;
                AssertManifestInvalid(() => PackageManifestCodec.NormalizePath("App/payload" + extension, "file path"));
            }
        }

        [TestMethod]
        public void StillAllowsBrowserScriptsUnderWebUi()
        {
            Assert.AreEqual(
                "App/WebUI/assets/index.js",
                PackageManifestCodec.NormalizePath("App/WebUI/assets/index.js", "file path"));
        }

        [TestMethod]
        public void RejectsManifestContainingReplacementCharacters()
        {
            var manifest = ReadManifestFixture();
            var json = new JavaScriptSerializer().Serialize(manifest);
            var polluted = json.Replace("\"version\":\"", "\"version\":\"\uFFFD");
            Assert.IsTrue(polluted.IndexOf('\uFFFD') >= 0, "test setup must inject U+FFFD");
            AssertManifestInvalid(() => PackageManifestCodec.Parse(polluted));
        }
    }
}
