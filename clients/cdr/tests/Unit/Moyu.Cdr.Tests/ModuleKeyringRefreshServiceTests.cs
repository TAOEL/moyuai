using System;
using System.IO;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Tests.Support;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class ModuleKeyringRefreshServiceTests
    {
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly DateTime Now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

        [TestMethod]
        public void OnlineRefreshReplacesStaleCacheAndReturnsFreshFetchedAt()
        {
            var package = ModuleTestPackage.Build(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Moyu.Cdr.Host.dll"),
                null,
                NewRoot(),
                "module.test.refresh.online",
                "1.0.0",
                Now,
                "Moyu.Cdr.Host.dll",
                null,
                "active",
                false);
            var cachePath = Path.Combine(package.Root, "Trust", "keyring-cache.json");
            var keyringJson = File.ReadAllText(package.KeyringPath, Utf8NoBom);
            ModuleTestTrust.SaveAndLoadCache(cachePath, keyringJson, package.RootKeysPath, Now);
            // 人为把 fetchedAt 推到 10 天前，模拟“随包缓存已过期”；generatedAt 保持真实值。
            var staleCache = File.ReadAllText(cachePath, Utf8NoBom)
                .Replace("2026-11-27T12:00:00Z", "2026-11-17T12:00:00Z");
            File.WriteAllText(cachePath, staleCache, Utf8NoBom);
            var service = new ModuleKeyringRefreshService(
                new StaticOnlineSource(() => keyringJson),
                (path, installed, at) => throw new AssertFailedException("offline fallback must not run"),
                (path, json, at) => ModuleTestTrust.SaveAndLoadCache(path, json, package.RootKeysPath, at));

            var result = service.Refresh(cachePath, false, Now);
            Assert.IsFalse(result.UsedCacheFallback);
            Assert.AreEqual(Now, result.FetchedAt);
        }

        [TestMethod]
        public void ExplicitOfflineUsesQualifiedCache()
        {
            var package = ModuleTestPackage.Build(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Moyu.Cdr.Host.dll"),
                null,
                NewRoot(),
                "module.test.refresh.offline",
                "1.0.0",
                Now,
                "Moyu.Cdr.Host.dll",
                null,
                "active",
                false);
            var cachePath = Path.Combine(package.Root, "Trust", "keyring-cache.json");
            ModuleTestTrust.SaveAndLoadCache(
                cachePath,
                File.ReadAllText(package.KeyringPath, Utf8NoBom),
                package.RootKeysPath,
                Now);
            var fallbackCalls = 0;
            var service = new ModuleKeyringRefreshService(
                new StaticOnlineSource(() => throw new CloudApiException(
                    "NETWORK_UNAVAILABLE", "offline", 0, null)),
                (path, installed, at) =>
                {
                    fallbackCalls++;
                    return ModuleTestTrust.LoadCachedCache(path, package.RootKeysPath, installed, at);
                });

            var result = service.Refresh(cachePath, false, Now.AddMinutes(1));
            Assert.AreEqual(1, fallbackCalls);
            Assert.IsTrue(result.UsedCacheFallback);
        }

        [TestMethod]
        public void CertificateFailureDoesNotFallBackToCache()
        {
            var fallbackCalls = 0;
            var service = new ModuleKeyringRefreshService(
                new StaticOnlineSource(() => throw new CloudApiException(
                    "TLS_CERTIFICATE_INVALID", "certificate", 0, null)),
                (path, installed, at) =>
                {
                    fallbackCalls++;
                    throw new AssertFailedException("cache fallback must not run for certificate failure");
                });

            Assert.ThrowsException<CloudApiException>(() => service.Refresh("ignored", false, Now));
            Assert.AreEqual(0, fallbackCalls);
        }

        private static string NewRoot()
        {
            var root = Path.Combine(Path.GetTempPath(), "moyu-refresh-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private sealed class StaticOnlineSource : IModuleKeyringOnlineSource
        {
            private readonly Func<string> _fetch;

            public StaticOnlineSource(Func<string> fetch)
            {
                _fetch = fetch;
            }

            public string FetchKeyringJson()
            {
                return _fetch();
            }
        }
    }
}
