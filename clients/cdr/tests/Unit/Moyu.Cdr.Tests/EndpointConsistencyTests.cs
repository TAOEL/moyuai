using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.AddonShell.Addons;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Core.Composition;

namespace Moyu.Cdr.Tests
{
    internal static class EndpointTestSupport
    {
        public static readonly string[] EnvironmentNames =
        {
            CloudEndpointConfig.BaseUrlEnvName,
            CloudEndpointConfig.UrlEnvName,
            CloudEndpointConfig.LegacyBaseUrlEnvName
        };

        public static string CreateRoot()
        {
            var root = Path.Combine(
                Path.GetTempPath(),
                "moyu-endpoint-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "Config"));
            return root;
        }

        public static void DeleteRoot(string root)
        {
            if (!string.IsNullOrWhiteSpace(root) && root.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
            {
                Directory.Delete(root, recursive: true);
            }
        }

        public static void WriteSettings(
            string root,
            string baseUrl,
            string productId,
            bool includeCloudSection = true)
        {
            var document = new Dictionary<string, object>
            {
                { "DockHostMode", "Debug" }
            };
            if (includeCloudSection)
            {
                document["Cloud"] = new Dictionary<string, object>
                {
                    { "BaseUrl", baseUrl },
                    { "ProductId", productId }
                };
            }
            File.WriteAllText(
                Path.Combine(root, "Config", "settings.json"),
                new JavaScriptSerializer().Serialize(document),
                new UTF8Encoding(false));
        }

        public static void WriteMalformedSettings(string root)
        {
            File.WriteAllText(
                Path.Combine(root, "Config", "settings.json"),
                "{ this is not json",
                new UTF8Encoding(false));
        }
    }

    [TestClass]
    public sealed class CloudEndpointConfigTests
    {
        private readonly Dictionary<string, string> _savedEnvironment = new Dictionary<string, string>();

        [TestInitialize]
        public void SaveEnvironment()
        {
            foreach (var name in EndpointTestSupport.EnvironmentNames)
            {
                _savedEnvironment[name] = Environment.GetEnvironmentVariable(name);
                Environment.SetEnvironmentVariable(name, null);
            }
        }

        [TestCleanup]
        public void RestoreEnvironment()
        {
            foreach (var pair in _savedEnvironment)
            {
                Environment.SetEnvironmentVariable(pair.Key, pair.Value);
            }
        }

        [TestMethod]
        public void EnvironmentBaseUrlWinsOverUrlLegacyAndSettings()
        {
            var root = EndpointTestSupport.CreateRoot();
            try
            {
                EndpointTestSupport.WriteSettings(
                    root,
                    "https://settings.example.test/api",
                    "settings-product");
                Environment.SetEnvironmentVariable(
                    CloudEndpointConfig.BaseUrlEnvName,
                    "https://base.example.test/api");
                Environment.SetEnvironmentVariable(
                    CloudEndpointConfig.UrlEnvName,
                    "https://url.example.test/api");
                Environment.SetEnvironmentVariable(
                    CloudEndpointConfig.LegacyBaseUrlEnvName,
                    "https://legacy.example.test/api");

                var endpoint = CloudEndpointConfig.Resolve(root);

                Assert.AreEqual("https://base.example.test/api", endpoint.BaseUrl);
                Assert.AreEqual("settings-product", endpoint.ProductId);
            }
            finally
            {
                EndpointTestSupport.DeleteRoot(root);
            }
        }

        [TestMethod]
        public void MoyuCloudUrlWinsWhenBaseUrlAndLegacyAreAbsent()
        {
            var root = EndpointTestSupport.CreateRoot();
            try
            {
                EndpointTestSupport.WriteSettings(
                    root,
                    "https://settings.example.test/api",
                    "settings-product");
                Environment.SetEnvironmentVariable(
                    CloudEndpointConfig.UrlEnvName,
                    "https://url.example.test/api");
                Environment.SetEnvironmentVariable(
                    CloudEndpointConfig.LegacyBaseUrlEnvName,
                    "https://legacy.example.test/api");

                var endpoint = CloudEndpointConfig.Resolve(root);

                Assert.AreEqual("https://url.example.test/api", endpoint.BaseUrl);
                Assert.AreEqual("settings-product", endpoint.ProductId);
            }
            finally
            {
                EndpointTestSupport.DeleteRoot(root);
            }
        }

        [TestMethod]
        public void SettingsAreUsedWhenNoEnvironmentOverrideExists()
        {
            var root = EndpointTestSupport.CreateRoot();
            try
            {
                EndpointTestSupport.WriteSettings(
                    root,
                    "https://settings.example.test/api/",
                    "settings-product");

                var endpoint = CloudEndpointConfig.Resolve(root);

                Assert.AreEqual("https://settings.example.test/api", endpoint.BaseUrl);
                Assert.AreEqual("settings-product", endpoint.ProductId);
            }
            finally
            {
                EndpointTestSupport.DeleteRoot(root);
            }
        }

        [TestMethod]
        public void OnlyMoyuCloudUrlMakesTwoInstallRootsResolveTheSameEndpoint()
        {
            var firstRoot = EndpointTestSupport.CreateRoot();
            var secondRoot = EndpointTestSupport.CreateRoot();
            try
            {
                Environment.SetEnvironmentVariable(
                    CloudEndpointConfig.UrlEnvName,
                    "https://shared.example.test");

                var first = CloudEndpointConfig.Resolve(firstRoot);
                var second = CloudEndpointConfig.Resolve(secondRoot);

                Assert.AreEqual(first.BaseUrl, second.BaseUrl);
                Assert.AreEqual(first.ProductId, second.ProductId);
                Assert.AreEqual("https://shared.example.test", first.BaseUrl);
            }
            finally
            {
                EndpointTestSupport.DeleteRoot(firstRoot);
                EndpointTestSupport.DeleteRoot(secondRoot);
            }
        }

        [TestMethod]
        public void MissingSettingsUsesCloudConfigFallback()
        {
            var root = EndpointTestSupport.CreateRoot();
            try
            {
                var endpoint = CloudEndpointConfig.Resolve(
                    root,
                    "https://fallback.example.test/api/",
                    "fallback-product");

                Assert.AreEqual("https://fallback.example.test/api", endpoint.BaseUrl);
                Assert.AreEqual("fallback-product", endpoint.ProductId);
            }
            finally
            {
                EndpointTestSupport.DeleteRoot(root);
            }
        }

        [TestMethod]
        public void ExistingSettingsWithoutCloudSectionUsesDefaultsAndIgnoresCloudConfig()
        {
            var root = EndpointTestSupport.CreateRoot();
            try
            {
                EndpointTestSupport.WriteSettings(root, string.Empty, string.Empty, includeCloudSection: false);

                var endpoint = CloudEndpointConfig.Resolve(
                    root,
                    "https://fallback.example.test",
                    "fallback-product");

                Assert.AreEqual(CloudEndpointConfig.DefaultBaseUrl, endpoint.BaseUrl);
                Assert.AreEqual(CloudEndpointConfig.DefaultProductId, endpoint.ProductId);
            }
            finally
            {
                EndpointTestSupport.DeleteRoot(root);
            }
        }

        [TestMethod]
        public void MalformedSettingsFailsClosedWithoutCloudConfigFallback()
        {
            var root = EndpointTestSupport.CreateRoot();
            try
            {
                EndpointTestSupport.WriteMalformedSettings(root);

                Assert.ThrowsException<InvalidOperationException>(() =>
                    CloudEndpointConfig.Resolve(
                        root,
                        "https://fallback.example.test",
                        "fallback-product"));
            }
            finally
            {
                EndpointTestSupport.DeleteRoot(root);
            }
        }

        [TestMethod]
        public void CloudSectionWithoutBaseUrlFailsClosed()
        {
            var root = EndpointTestSupport.CreateRoot();
            try
            {
                var document = new Dictionary<string, object>
                {
                    { "Cloud", new Dictionary<string, object> { { "ProductId", "only-product" } } }
                };
                File.WriteAllText(
                    Path.Combine(root, "Config", "settings.json"),
                    new JavaScriptSerializer().Serialize(document),
                    new UTF8Encoding(false));

                Assert.ThrowsException<InvalidOperationException>(() =>
                    CloudEndpointConfig.Resolve(root));
            }
            finally
            {
                EndpointTestSupport.DeleteRoot(root);
            }
        }

        [TestMethod]
        public void NonLoopbackHttpIsRejectedButLoopbackIsAllowed()
        {
            Assert.AreEqual(
                "http://127.0.0.1:3000",
                CloudEndpointConfig.NormalizeBaseUrl("http://127.0.0.1:3000"));
            Assert.AreEqual(
                "http://localhost:3000",
                CloudEndpointConfig.NormalizeBaseUrl("http://localhost:3000"));
            Assert.ThrowsException<ArgumentException>(() =>
                CloudEndpointConfig.NormalizeBaseUrl("http://cloud.example.test"));
        }

        [TestMethod]
        public void UserInfoQueryAndFragmentAreRejected()
        {
            Assert.ThrowsException<ArgumentException>(() =>
                CloudEndpointConfig.NormalizeBaseUrl("https://user:pass@cloud.example.test"));
            Assert.ThrowsException<ArgumentException>(() =>
                CloudEndpointConfig.NormalizeBaseUrl("https://cloud.example.test/api?x=1"));
            Assert.ThrowsException<ArgumentException>(() =>
                CloudEndpointConfig.NormalizeBaseUrl("https://cloud.example.test/api#fragment"));
        }

        [TestMethod]
        public void HttpsApiPathIsPreserved()
        {
            Assert.AreEqual(
                "https://cloud.example.test/api",
                CloudEndpointConfig.NormalizeBaseUrl("https://cloud.example.test/api/"));
        }
    }

    [TestClass]
    public sealed class ModuleLayoutRootTests
    {
        [TestMethod]
        public void AppAndModuleVersionPathsResolveToTheSameInstallRoot()
        {
            var root = EndpointTestSupport.CreateRoot();
            try
            {
                var appPath = Path.Combine(root, "App", "Moyu.Cdr.AddonShell.dll");
                var modulePath = Path.Combine(
                    root,
                    "Addons",
                    "Moyu.Cdr",
                    "modules",
                    "Moyu.Cdr",
                    "1.1.0",
                    "Moyu.Cdr.Core.dll");
                Directory.CreateDirectory(Path.GetDirectoryName(appPath));
                Directory.CreateDirectory(Path.GetDirectoryName(modulePath));

                Assert.AreEqual(root, ModuleLayout.ResolveInstallRootFromAssemblyPath(appPath));
                Assert.AreEqual(root, ModuleLayout.ResolveInstallRootFromAssemblyPath(modulePath));
            }
            finally
            {
                EndpointTestSupport.DeleteRoot(root);
            }
        }

        [TestMethod]
        public void DefaultAndCustomInstallRootsUseTheirOwnSettings()
        {
            var defaultRoot = EndpointTestSupport.CreateRoot();
            var customRoot = EndpointTestSupport.CreateRoot();
            try
            {
                EndpointTestSupport.WriteSettings(
                    defaultRoot,
                    "https://default.example.test",
                    "default-product");
                EndpointTestSupport.WriteSettings(
                    customRoot,
                    "https://custom.example.test",
                    "custom-product");

                var defaultEndpoint = CloudEndpointConfig.Resolve(defaultRoot);
                var customEndpoint = CloudEndpointConfig.Resolve(customRoot);

                Assert.AreEqual("https://default.example.test", defaultEndpoint.BaseUrl);
                Assert.AreEqual("https://custom.example.test", customEndpoint.BaseUrl);
                Assert.AreEqual("default-product", defaultEndpoint.ProductId);
                Assert.AreEqual("custom-product", customEndpoint.ProductId);
            }
            finally
            {
                EndpointTestSupport.DeleteRoot(defaultRoot);
                EndpointTestSupport.DeleteRoot(customRoot);
            }
        }
    }

    [TestClass]
    public sealed class CloudGateRuntimeTests
    {
        private int _factoryCalls;
        private readonly Dictionary<string, string> _savedEnvironment = new Dictionary<string, string>();

        [TestInitialize]
        public void SetUp()
        {
            foreach (var name in EndpointTestSupport.EnvironmentNames)
            {
                _savedEnvironment[name] = Environment.GetEnvironmentVariable(name);
                Environment.SetEnvironmentVariable(name, null);
            }
            CloudGateRuntime.ResetForTests();
            _factoryCalls = 0;
        }

        [TestCleanup]
        public void TearDown()
        {
            CloudGateRuntime.ResetForTests();
            foreach (var pair in _savedEnvironment)
            {
                Environment.SetEnvironmentVariable(pair.Key, pair.Value);
            }
        }

        private void InstallFakeFactory(int delayMilliseconds = 0)
        {
            CloudGateRuntime.SetFactoryForTests((baseUrl, productId, appVersion, deviceName) =>
            {
                Interlocked.Increment(ref _factoryCalls);
                if (delayMilliseconds > 0) Thread.Sleep(delayMilliseconds);
                var gate = new PermissiveCloudGate();
                gate.BaseUrl = baseUrl;
                gate.ProductId = productId;
                return gate;
            });
        }

        [TestMethod]
        public void HostFirstThenShellReturnsSameGate()
        {
            Environment.SetEnvironmentVariable(
                CloudEndpointConfig.UrlEnvName,
                "https://shared.example.test/api");
            InstallFakeFactory();
            var hostRoot = EndpointTestSupport.CreateRoot();
            var shellRoot = EndpointTestSupport.CreateRoot();
            try
            {
                var hostGate = CloudRuntime.GetGate(null, null, hostRoot);
                var shellEndpoint = CloudEndpointConfig.Resolve(shellRoot);
                var shellGate = CloudGateRuntime.GetGate(
                    shellEndpoint.BaseUrl,
                    shellEndpoint.ProductId);

                Assert.IsNotNull(hostGate);
                Assert.IsNotNull(shellGate);
                Assert.AreSame(hostGate, shellGate);
                Assert.AreEqual(1, _factoryCalls);
            }
            finally
            {
                EndpointTestSupport.DeleteRoot(hostRoot);
                EndpointTestSupport.DeleteRoot(shellRoot);
            }
        }

        [TestMethod]
        public void ShellFirstThenHostReturnsSameGate()
        {
            Environment.SetEnvironmentVariable(
                CloudEndpointConfig.UrlEnvName,
                "https://shared.example.test/api");
            InstallFakeFactory();
            var hostRoot = EndpointTestSupport.CreateRoot();
            var shellRoot = EndpointTestSupport.CreateRoot();
            try
            {
                var shellEndpoint = CloudEndpointConfig.Resolve(shellRoot);
                var shellGate = CloudGateRuntime.GetGate(
                    shellEndpoint.BaseUrl,
                    shellEndpoint.ProductId);
                var hostGate = CloudRuntime.GetGate(null, null, hostRoot);

                Assert.IsNotNull(shellGate);
                Assert.IsNotNull(hostGate);
                Assert.AreSame(shellGate, hostGate);
                Assert.AreEqual(1, _factoryCalls);
            }
            finally
            {
                EndpointTestSupport.DeleteRoot(hostRoot);
                EndpointTestSupport.DeleteRoot(shellRoot);
            }
        }

        [TestMethod]
        public void SameEndpointAndProductReuseTheSameGate()
        {
            InstallFakeFactory();

            var first = CloudGateRuntime.GetGate("https://cloud.example.test/api", "prod_a");
            var second = CloudGateRuntime.GetGate("https://cloud.example.test/api", "prod_a");

            Assert.AreSame(first, second);
            Assert.AreEqual(1, _factoryCalls);
        }

        [TestMethod]
        public void EndpointMismatchIsRejected()
        {
            InstallFakeFactory();
            CloudGateRuntime.GetGate("https://a.example.test/api", "prod_a");

            Assert.ThrowsException<CloudGateIdentityMismatchException>(() =>
                CloudGateRuntime.GetGate("https://b.example.test/api", "prod_a"));
        }

        [TestMethod]
        public void ProductMismatchIsRejected()
        {
            InstallFakeFactory();
            CloudGateRuntime.GetGate("https://a.example.test/api", "prod_a");

            Assert.ThrowsException<CloudGateIdentityMismatchException>(() =>
                CloudGateRuntime.GetGate("https://a.example.test/api", "prod_b"));
        }

        [TestMethod]
        public void InitializationFailureIsFailClosedAndDoesNotRetry()
        {
            CloudGateRuntime.SetFactoryForTests((baseUrl, productId, appVersion, deviceName) =>
            {
                Interlocked.Increment(ref _factoryCalls);
                throw new InvalidOperationException("test initialization failure");
            });

            var first = CloudGateRuntime.GetGate("https://cloud.example.test", "prod_a");
            var second = CloudGateRuntime.GetGate("https://cloud.example.test", "prod_a");

            Assert.IsNull(first);
            Assert.IsNull(second);
            Assert.AreEqual(1, _factoryCalls);
        }

        [TestMethod]
        public void ConcurrentFirstInitializationCreatesExactlyOneGate()
        {
            InstallFakeFactory(delayMilliseconds: 20);
            var nulls = 0;
            var gates = new ICloudAccessGate[16];

            Parallel.For(0, gates.Length, index =>
            {
                var gate = CloudGateRuntime.GetGate("https://cloud.example.test", "prod_a");
                gates[index] = gate;
                if (gate == null) Interlocked.Increment(ref nulls);
            });

            Assert.AreEqual(1, _factoryCalls);
            Assert.AreEqual(0, nulls);
            for (var index = 1; index < gates.Length; index++)
            {
                Assert.AreSame(gates[0], gates[index]);
            }
        }

        [TestMethod]
        public void DownloadClientUsesGateBaseUrlExactly()
        {
            var gate = new PermissiveCloudGate();
            gate.BaseUrl = "https://cloud.example.test/api";
            gate.ProductId = "prod_a";

            var client = CloudGateRuntime.CreateApiClient(gate);

            Assert.AreEqual(gate.BaseUrl, client.BaseUrl);
        }
    }

    [TestClass]
    public sealed class ModuleOperationCoordinatorTests
    {
        [TestInitialize]
        public void SetUp()
        {
            ModuleOperationCoordinator.ResetForTests();
        }

        [TestCleanup]
        public void TearDown()
        {
            ModuleOperationCoordinator.ResetForTests();
        }

        [TestMethod]
        public void StartupAndUpdateCannotBothEnter()
        {
            Assert.IsTrue(ModuleOperationCoordinator.TryEnter(ModuleOperationKind.Startup));
            Assert.AreEqual(ModuleOperationKind.Startup, ModuleOperationCoordinator.Current);
            Assert.IsFalse(ModuleOperationCoordinator.TryEnter(ModuleOperationKind.Update));

            ModuleOperationCoordinator.Exit(ModuleOperationKind.Startup);
            Assert.AreEqual(ModuleOperationKind.None, ModuleOperationCoordinator.Current);
            Assert.IsTrue(ModuleOperationCoordinator.TryEnter(ModuleOperationKind.Update));
            ModuleOperationCoordinator.Exit(ModuleOperationKind.Update);
        }

        [TestMethod]
        public void ConcurrentEntryHasExactlyOneWinner()
        {
            var successes = 0;
            var failures = 0;
            var barrier = new Barrier(16);

            Parallel.For(0, 16, _ =>
            {
                var entered = ModuleOperationCoordinator.TryEnter(ModuleOperationKind.Startup);
                if (entered)
                {
                    Interlocked.Increment(ref successes);
                }
                else
                {
                    Interlocked.Increment(ref failures);
                }
                barrier.SignalAndWait();
                if (entered)
                {
                    ModuleOperationCoordinator.Exit(ModuleOperationKind.Startup);
                }
            });

            Assert.AreEqual(1, successes);
            Assert.AreEqual(15, failures);
        }

        [TestMethod]
        public void ExitWithWrongOperationIsRejected()
        {
            Assert.IsTrue(ModuleOperationCoordinator.TryEnter(ModuleOperationKind.Startup));
            Assert.ThrowsException<InvalidOperationException>(() =>
                ModuleOperationCoordinator.Exit(ModuleOperationKind.Update));
        }
    }

    [TestClass]
    public sealed class UpdateConfirmationPolicyTests
    {
        [TestMethod]
        public void OnlyYesConfirmsInstallation()
        {
            Assert.IsTrue(UpdateConfirmationPolicy.IsConfirmed(System.Windows.MessageBoxResult.Yes));
            Assert.IsFalse(UpdateConfirmationPolicy.IsConfirmed(System.Windows.MessageBoxResult.No));
            Assert.IsFalse(UpdateConfirmationPolicy.IsConfirmed(System.Windows.MessageBoxResult.None));
            Assert.IsFalse(UpdateConfirmationPolicy.IsConfirmed(System.Windows.MessageBoxResult.Cancel));
        }
    }
}
