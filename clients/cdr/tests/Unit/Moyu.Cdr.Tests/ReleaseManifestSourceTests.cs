using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.Tests
{
    // T4-08 卡 2 补充：清单交付源的本地校验（不发起真实网络请求）。
    [TestClass]
    public sealed class ReleaseManifestSourceTests
    {
        [TestMethod]
        public void RejectsInsecureBaseUrlExceptLocalhost()
        {
            AssertThrows<ArgumentException>(() => new HttpReleaseManifestSource("http://updates.example.test"));
            var source = new HttpReleaseManifestSource("https://updates.example.test", 5000);
            Assert.AreEqual("https://updates.example.test", source.BaseUrl);
            // 本机调试允许明文 HTTP，但必须显式打开开关。
            AssertThrows<ArgumentException>(() => new HttpReleaseManifestSource("http://127.0.0.1:3000"));
            var local = new HttpReleaseManifestSource("http://127.0.0.1:3000", 5000, true);
            Assert.AreEqual("http://127.0.0.1:3000", local.BaseUrl);
        }

        [TestMethod]
        public void RejectsMalformedManifestDigestBeforeAnyRequest()
        {
            var source = new HttpReleaseManifestSource("https://updates.example.test");
            AssertManifestCode("RELEASE_MANIFEST_DIGEST_INVALID", () => source.FetchManifest("not-a-digest"));
            AssertManifestCode("RELEASE_MANIFEST_DIGEST_INVALID", () => source.FetchManifest(new string('A', 64)));
            AssertManifestCode("RELEASE_MANIFEST_DIGEST_INVALID", () => source.FetchManifest(new string('a', 63)));
            AssertManifestCode("RELEASE_MANIFEST_DIGEST_INVALID", () => source.FetchManifest(null));
        }

        [TestMethod]
        public void SizeBudgetMatchesServerSideLimit()
        {
            // 与服务端 RELEASE_MANIFEST_MAX_BYTES 保持一致，避免两边预算漂移。
            Assert.AreEqual(8 * 1024 * 1024, HttpReleaseManifestSource.MaxManifestBytes);
        }

        private static void AssertManifestCode(string expected, Action action)
        {
            try
            {
                action();
            }
            catch (ReleaseManifestSourceException exception)
            {
                Assert.AreEqual(expected, exception.Code);
                return;
            }
            Assert.Fail("expected " + expected);
        }

        private static void AssertThrows<T>(Action action) where T : Exception
        {
            try
            {
                action();
            }
            catch (T)
            {
                return;
            }
            Assert.Fail("expected " + typeof(T).Name);
        }
    }
}
