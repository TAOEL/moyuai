using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class ReleaseIntegrityVerifierTests
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        [TestMethod]
        public void ValidPackageAndManifestPass()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var package = Path.Combine(root, "setup.exe");
                File.WriteAllBytes(package, fixture.PackageBytes);
                var verifier = new ReleaseIntegrityVerifier(
                    new ReleaseTrustStore(fixture.RootTrust),
                    new FakeAuthenticode(ValidCheck("aabbcc")));

                var result = verifier.VerifyPackage(
                    fixture.Metadata,
                    fixture.Keyring,
                    package,
                    fixture.ManifestJson,
                    true,
                    AuthenticodePolicy.Required,
                    new[] { "AA:BB:CC" });

                Assert.IsNotNull(result.Manifest);
                Assert.AreEqual(fixture.Metadata.PackageSha256, result.PackageSha256);
                Assert.IsTrue(result.Authenticode.IsValid);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void BadPackageHashIsRejected()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var package = Path.Combine(root, "setup.exe");
                File.WriteAllBytes(package, fixture.PackageBytes);
                fixture.Metadata.PackageSha256 = new string('0', 64);
                var verifier = new ReleaseIntegrityVerifier(
                    new ReleaseTrustStore(fixture.RootTrust),
                    new FakeAuthenticode(ValidCheck("aabbcc")));

                AssertCode("RELEASE_PACKAGE_HASH_INVALID", () => verifier.VerifyPackage(
                    fixture.Metadata,
                    fixture.Keyring,
                    package,
                    fixture.ManifestJson,
                    true,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" }));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void TamperedManifestSignatureIsRejected()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var package = Path.Combine(root, "setup.exe");
                File.WriteAllBytes(package, fixture.PackageBytes);
                var manifest = (IDictionary<string, object>)fixture.ManifestObject;
                manifest["version"] = "0.9.0";
                var verifier = new ReleaseIntegrityVerifier(
                    new ReleaseTrustStore(fixture.RootTrust),
                    new FakeAuthenticode(ValidCheck("aabbcc")));

                AssertCode("RELEASE_MANIFEST_SIGNATURE_INVALID", () => verifier.VerifyPackage(
                    fixture.Metadata,
                    fixture.Keyring,
                    package,
                    Serializer.Serialize(manifest),
                    true,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" }));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void MissingManifestIsRejectedForStable()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var package = Path.Combine(root, "setup.exe");
                File.WriteAllBytes(package, fixture.PackageBytes);
                var verifier = new ReleaseIntegrityVerifier(
                    new ReleaseTrustStore(fixture.RootTrust),
                    new FakeAuthenticode(ValidCheck("aabbcc")));

                AssertCode("RELEASE_MANIFEST_REQUIRED", () => verifier.VerifyPackage(
                    fixture.Metadata,
                    fixture.Keyring,
                    package,
                    null,
                    true,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" }));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void ManifestKeyWithWrongPurposeIsRejected()
        {
            var fixture = new IntegrityFixture(manifestPurpose: "release-metadata");
            var root = NewTempRoot();
            try
            {
                var package = Path.Combine(root, "setup.exe");
                File.WriteAllBytes(package, fixture.PackageBytes);
                var verifier = new ReleaseIntegrityVerifier(
                    new ReleaseTrustStore(fixture.RootTrust),
                    new FakeAuthenticode(ValidCheck("aabbcc")));

                AssertCode("RELEASE_MANIFEST_KEY_UNAVAILABLE", () => verifier.VerifyPackage(
                    fixture.Metadata,
                    fixture.Keyring,
                    package,
                    fixture.ManifestJson,
                    true,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" }));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void AuthenticodeMustBeValidAndAllowlisted()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var package = Path.Combine(root, "setup.exe");
                File.WriteAllBytes(package, fixture.PackageBytes);
                var unsigned = new FakeAuthenticode(new AuthenticodeCheck
                {
                    IsValid = false,
                    ErrorCode = "UNSIGNED"
                });
                var verifier = new ReleaseIntegrityVerifier(
                    new ReleaseTrustStore(fixture.RootTrust),
                    unsigned);
                AssertCode("RELEASE_AUTHENTICODE_INVALID", () => verifier.VerifyPackage(
                    fixture.Metadata,
                    fixture.Keyring,
                    package,
                    fixture.ManifestJson,
                    true,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" }));

                var wrongSigner = new FakeAuthenticode(ValidCheck("ddeeff"));
                var verifier2 = new ReleaseIntegrityVerifier(
                    new ReleaseTrustStore(fixture.RootTrust),
                    wrongSigner);
                AssertCode("RELEASE_AUTHENTICODE_SIGNER_NOT_ALLOWED", () => verifier2.VerifyPackage(
                    fixture.Metadata,
                    fixture.Keyring,
                    package,
                    fixture.ManifestJson,
                    true,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" }));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void TrialTestBuildCanAllowUnsignedButNotBadSignature()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var package = Path.Combine(root, "setup.exe");
                File.WriteAllBytes(package, fixture.PackageBytes);
                var unsigned = new FakeAuthenticode(new AuthenticodeCheck
                {
                    IsValid = false,
                    ErrorCode = "UNSIGNED"
                });
                var verifier = new ReleaseIntegrityVerifier(
                    new ReleaseTrustStore(fixture.RootTrust),
                    unsigned);
                var result = verifier.VerifyPackage(
                    fixture.Metadata,
                    fixture.Keyring,
                    package,
                    fixture.ManifestJson,
                    true,
                    AuthenticodePolicy.AllowUnsignedForTrialTestBuild,
                    null);
                Assert.IsFalse(result.Authenticode.IsValid);

                var bad = new FakeAuthenticode(new AuthenticodeCheck
                {
                    IsValid = false,
                    ErrorCode = "BAD_DIGEST"
                });
                var verifier2 = new ReleaseIntegrityVerifier(
                    new ReleaseTrustStore(fixture.RootTrust),
                    bad);
                AssertCode("RELEASE_AUTHENTICODE_INVALID", () => verifier2.VerifyPackage(
                    fixture.Metadata,
                    fixture.Keyring,
                    package,
                    fixture.ManifestJson,
                    true,
                    AuthenticodePolicy.AllowUnsignedForTrialTestBuild,
                    null));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void PackageDirectoryVerifiesEveryListedFile()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var contents = new Dictionary<string, string>
                {
                    { "App/Moyu.Cdr.AddonShell.dll", "addon-shell-fixture-v1\n" },
                    { "App/Moyu.Cdr.Host.dll", "host-fixture-v1\n" },
                    { "App/WebUI/assets/index.js", "console.log('moyu fixture');\n" },
                    { "App/WebUI/index.html", "<!doctype html><title>moyu fixture</title>\n" },
                    { "installer/Install-Moyu.Cdr.ps1", "Write-Output 'moyu fixture'\n" }
                };
                foreach (var item in contents)
                {
                    var path = Path.Combine(root, item.Key.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, item.Value, new UTF8Encoding(false));
                }
                ReleaseIntegrityVerifier.VerifyPackageDirectory(fixture.Manifest, root);

                File.WriteAllText(
                    Path.Combine(root, "App", "Moyu.Cdr.Host.dll"),
                    "tampered--------",
                    new UTF8Encoding(false));
                AssertCode("RELEASE_PACKAGE_FILE_HASH_INVALID", () =>
                    ReleaseIntegrityVerifier.VerifyPackageDirectory(fixture.Manifest, root));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void ExpiredManifestKeyIsRejected()
        {
            var fixture = new IntegrityFixture();
            fixture.Keyring.Keys[1].ValidTo = "2025-01-01T00:00:00Z";
            var root = NewTempRoot();
            try
            {
                var package = Path.Combine(root, "setup.exe");
                File.WriteAllBytes(package, fixture.PackageBytes);
                var verifier = new ReleaseIntegrityVerifier(
                    new ReleaseTrustStore(fixture.RootTrust),
                    new FakeAuthenticode(ValidCheck("aabbcc")));

                AssertCode("RELEASE_MANIFEST_KEY_UNAVAILABLE", () => verifier.VerifyPackage(
                    fixture.Metadata,
                    fixture.Keyring,
                    package,
                    fixture.ManifestJson,
                    true,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" }));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void AcquisitionRejectsTamperedKeyringBeforeDownload()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var targetDirectory = Path.Combine(root, "downloads");
                var source = new FixtureArtifactSource(fixture.PackageBytes);
                var service = new ReleasePackageAcquisitionService(
                    new FakeFeed(fixture.KeyringJson.Replace("\"version\":1", "\"version\":2")),
                    new FakeManifestSource(fixture.ManifestJson),
                    new ReleaseTrustStore(fixture.RootTrust),
                    new ReleaseDownloader(source),
                    new ReleaseIntegrityVerifier(
                        new ReleaseTrustStore(fixture.RootTrust),
                        new FakeAuthenticode(ValidCheck("aabbcc"))));

                AssertCode("RELEASE_KEYRING_SIGNATURE_INVALID", () => service.Acquire(
                    new Uri("https://updates.example.test/"),
                    fixture.Metadata,
                    targetDirectory,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" },
                    null,
                    CancellationToken.None));
                Assert.IsFalse(Directory.Exists(targetDirectory) &&
                               Directory.GetFiles(targetDirectory).Length > 0);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void AcquisitionRejectsConcurrentSecondDownload()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var targetDirectory = Path.Combine(root, "downloads");
                var source = new BlockingArtifactSource(fixture.PackageBytes);
                var service = new ReleasePackageAcquisitionService(
                    new FakeFeed(fixture.KeyringJson),
                    new FakeManifestSource(fixture.ManifestJson),
                    new ReleaseTrustStore(fixture.RootTrust),
                    new ReleaseDownloader(source),
                    new ReleaseIntegrityVerifier(
                        new ReleaseTrustStore(fixture.RootTrust),
                        new FakeAuthenticode(ValidCheck("aabbcc"))));

                var first = Task.Run(() => service.Acquire(
                    new Uri("https://updates.example.test/"),
                    fixture.Metadata,
                    targetDirectory,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" },
                    null,
                    CancellationToken.None));
                Assert.IsTrue(source.Started.Wait(5000), "first download did not start");
                AssertDownloadCode("RELEASE_DOWNLOAD_BUSY", () => service.Acquire(
                    new Uri("https://updates.example.test/"),
                    fixture.Metadata,
                    targetDirectory,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" },
                    null,
                    CancellationToken.None));
                source.Continue.Set();
                first.GetAwaiter().GetResult();
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void AcquisitionVerifiesKeyringDownloadAndPackageBeforeHandingOff()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var targetDirectory = Path.Combine(root, "downloads");
                var service = new ReleasePackageAcquisitionService(
                    new FakeFeed(fixture.KeyringJson),
                    new FakeManifestSource(fixture.ManifestJson),
                    new ReleaseTrustStore(fixture.RootTrust),
                    new ReleaseDownloader(new FixtureArtifactSource(fixture.PackageBytes)),
                    new ReleaseIntegrityVerifier(
                        new ReleaseTrustStore(fixture.RootTrust),
                        new FakeAuthenticode(ValidCheck("aabbcc"))));

                var result = service.Acquire(
                    new Uri("https://updates.example.test/"),
                    fixture.Metadata,
                    targetDirectory,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" },
                    null,
                    CancellationToken.None);

                Assert.IsTrue(File.Exists(result.PackagePath));
                Assert.AreEqual(
                    fixture.Metadata.PackageFileName,
                    Path.GetFileName(result.PackagePath));
                CollectionAssert.AreEqual(fixture.PackageBytes, File.ReadAllBytes(result.PackagePath));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void AcquisitionDeletesDownloadedExeWhenAuthenticodeFails()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var targetDirectory = Path.Combine(root, "downloads");
                var service = new ReleasePackageAcquisitionService(
                    new FakeFeed(fixture.KeyringJson),
                    new FakeManifestSource(fixture.ManifestJson),
                    new ReleaseTrustStore(fixture.RootTrust),
                    new ReleaseDownloader(new FixtureArtifactSource(fixture.PackageBytes)),
                    new ReleaseIntegrityVerifier(
                        new ReleaseTrustStore(fixture.RootTrust),
                        new FakeAuthenticode(new AuthenticodeCheck
                        {
                            IsValid = false,
                            ErrorCode = "BAD_DIGEST",
                            ErrorMessage = "signature digest is broken"
                        })));

                AssertCode("RELEASE_AUTHENTICODE_INVALID", () => service.Acquire(
                    new Uri("https://updates.example.test/"),
                    fixture.Metadata,
                    targetDirectory,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" },
                    null,
                    CancellationToken.None));
                Assert.IsFalse(File.Exists(Path.Combine(targetDirectory, fixture.Metadata.PackageFileName)));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void AcquisitionFetchesManifestSidecarBySignedDigest()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var targetDirectory = Path.Combine(root, "downloads");
                var manifests = new FakeManifestSource(fixture.ManifestJson);
                var service = new ReleasePackageAcquisitionService(
                    new FakeFeed(fixture.KeyringJson),
                    manifests,
                    new ReleaseTrustStore(fixture.RootTrust),
                    new ReleaseDownloader(new FixtureArtifactSource(fixture.PackageBytes)),
                    new ReleaseIntegrityVerifier(
                        new ReleaseTrustStore(fixture.RootTrust),
                        new FakeAuthenticode(ValidCheck("aabbcc"))));

                var result = service.Acquire(
                    new Uri("https://updates.example.test/"),
                    fixture.Metadata,
                    targetDirectory,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" },
                    null,
                    CancellationToken.None);

                // 关键契约：清单必须按签名 Metadata 里声明的摘要去取，调用方无权指定。
                Assert.AreEqual(1, manifests.Calls);
                Assert.AreEqual(fixture.Metadata.PackageManifestSha256, manifests.LastDigest);
                Assert.IsNotNull(result.Manifest);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void AcquisitionStopsBeforeDownloadWhenManifestSidecarIsUnavailable()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var targetDirectory = Path.Combine(root, "downloads");
                var artifacts = new BlockingArtifactSource(fixture.PackageBytes);
                var service = new ReleasePackageAcquisitionService(
                    new FakeFeed(fixture.KeyringJson),
                    new FakeManifestSource(new byte[0], "RELEASE_MANIFEST_NOT_FOUND"),
                    new ReleaseTrustStore(fixture.RootTrust),
                    new ReleaseDownloader(artifacts),
                    new ReleaseIntegrityVerifier(
                        new ReleaseTrustStore(fixture.RootTrust),
                        new FakeAuthenticode(ValidCheck("aabbcc"))));

                AssertCode("RELEASE_MANIFEST_NOT_FOUND", () => service.Acquire(
                    new Uri("https://updates.example.test/"),
                    fixture.Metadata,
                    targetDirectory,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" },
                    null,
                    CancellationToken.None));
                // 清单拿不到就不该开始下载，也不该留下任何可执行文件。
                Assert.IsFalse(artifacts.Started.IsSet, "download must not start without a manifest");
                Assert.IsFalse(File.Exists(Path.Combine(targetDirectory, fixture.Metadata.PackageFileName)));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void AcquisitionRejectsManifestThatDoesNotMatchSignedDigest()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var targetDirectory = Path.Combine(root, "downloads");
                // 模拟服务端/MITM 换了一份别的清单：签名可能有效，但摘要绑定必须失败。
                fixture.Metadata.PackageManifestSha256 = new string('a', 64);
                var service = new ReleasePackageAcquisitionService(
                    new FakeFeed(fixture.KeyringJson),
                    new FakeManifestSource(fixture.ManifestJson),
                    new ReleaseTrustStore(fixture.RootTrust),
                    new ReleaseDownloader(new FixtureArtifactSource(fixture.PackageBytes)),
                    new ReleaseIntegrityVerifier(
                        new ReleaseTrustStore(fixture.RootTrust),
                        new FakeAuthenticode(ValidCheck("aabbcc"))));

                AssertCode("RELEASE_MANIFEST_DIGEST_INVALID", () => service.Acquire(
                    new Uri("https://updates.example.test/"),
                    fixture.Metadata,
                    targetDirectory,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" },
                    null,
                    CancellationToken.None));
                Assert.IsFalse(File.Exists(Path.Combine(targetDirectory, fixture.Metadata.PackageFileName)));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void AcquisitionRejectsManifestWithBrokenSignatureFromSidecar()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var targetDirectory = Path.Combine(root, "downloads");
                var tampered = (IDictionary<string, object>)fixture.ManifestObject;
                tampered["version"] = "0.9.0";
                var service = new ReleasePackageAcquisitionService(
                    new FakeFeed(fixture.KeyringJson),
                    new FakeManifestSource(Serializer.Serialize(tampered)),
                    new ReleaseTrustStore(fixture.RootTrust),
                    new ReleaseDownloader(new FixtureArtifactSource(fixture.PackageBytes)),
                    new ReleaseIntegrityVerifier(
                        new ReleaseTrustStore(fixture.RootTrust),
                        new FakeAuthenticode(ValidCheck("aabbcc"))));

                AssertCode("RELEASE_MANIFEST_SIGNATURE_INVALID", () => service.Acquire(
                    new Uri("https://updates.example.test/"),
                    fixture.Metadata,
                    targetDirectory,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" },
                    null,
                    CancellationToken.None));
                Assert.IsFalse(File.Exists(Path.Combine(targetDirectory, fixture.Metadata.PackageFileName)));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void AcquisitionRejectsReleaseWithoutManifestDigest()
        {
            var fixture = new IntegrityFixture();
            var root = NewTempRoot();
            try
            {
                var targetDirectory = Path.Combine(root, "downloads");
                fixture.Metadata.PackageManifestSha256 = string.Empty;
                var manifests = new FakeManifestSource(fixture.ManifestJson);
                var service = new ReleasePackageAcquisitionService(
                    new FakeFeed(fixture.KeyringJson),
                    manifests,
                    new ReleaseTrustStore(fixture.RootTrust),
                    new ReleaseDownloader(new FixtureArtifactSource(fixture.PackageBytes)),
                    new ReleaseIntegrityVerifier(
                        new ReleaseTrustStore(fixture.RootTrust),
                        new FakeAuthenticode(ValidCheck("aabbcc"))));

                AssertCode("RELEASE_MANIFEST_REQUIRED", () => service.Acquire(
                    new Uri("https://updates.example.test/"),
                    fixture.Metadata,
                    targetDirectory,
                    AuthenticodePolicy.Required,
                    new[] { "aabbcc" },
                    null,
                    CancellationToken.None));
                Assert.AreEqual(0, manifests.Calls);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [TestMethod]
        public void WinVerifyTrustAcceptsKnownSignedDotnetHostWhenAvailable()
        {
            var dotnet = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "dotnet",
                "dotnet.exe");
            if (!File.Exists(dotnet))
            {
                Assert.Inconclusive("dotnet host is not installed at the standard location");
            }
            var result = new WinVerifyTrustAuthenticodeVerifier().Verify(dotnet);
            Assert.IsTrue(result.IsValid, result.ErrorCode + " " + result.ErrorMessage);
            Assert.IsFalse(string.IsNullOrEmpty(result.SignerThumbprint));
        }

        [TestMethod]
        public void WinVerifyTrustReportsUnsignedFileAsInvalid()
        {
            var root = NewTempRoot();
            try
            {
                var file = Path.Combine(root, "unsigned.exe");
                File.WriteAllText(file, "MZ-not-a-real-signed-pe", new UTF8Encoding(false));
                var result = new WinVerifyTrustAuthenticodeVerifier().Verify(file);
                Assert.IsFalse(result.IsValid);
                Assert.IsFalse(string.IsNullOrEmpty(result.ErrorCode));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static AuthenticodeCheck ValidCheck(string thumbprint)
        {
            return new AuthenticodeCheck
            {
                IsValid = true,
                SignerThumbprint = thumbprint,
                SignerSubject = "CN=Moyu test"
            };
        }

        private static void AssertCode(string code, Action action)
        {
            try
            {
                action();
                Assert.Fail("expected " + code);
            }
            catch (ReleaseContractException exception)
            {
                Assert.AreEqual(code, exception.Code);
            }
        }

        private static void AssertDownloadCode(string code, Action action)
        {
            try
            {
                action();
                Assert.Fail("expected " + code);
            }
            catch (ReleaseDownloadException exception)
            {
                Assert.AreEqual(code, exception.Code);
            }
        }

        private static string NewTempRoot()
        {
            var root = Path.Combine(Path.GetTempPath(), "moyu-t4-08-integrity-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private sealed class FakeAuthenticode : IAuthenticodeVerifier
        {
            private readonly AuthenticodeCheck _check;

            public FakeAuthenticode(AuthenticodeCheck check)
            {
                _check = check;
            }

            public AuthenticodeCheck Verify(string filePath)
            {
                return _check;
            }
        }

        private sealed class FakeFeed : IReleaseFeedSource
        {
            private readonly string _keyring;

            public FakeFeed(string keyring)
            {
                _keyring = keyring;
            }

            public string FetchLatest(string productId, string channel, string hostVersion, string clientVersion)
            {
                throw new ReleaseFeedNotFoundException("not used in acquisition tests");
            }

            public string FetchKeyring()
            {
                return _keyring;
            }
        }

        private sealed class FakeManifestSource : IReleaseManifestSource
        {
            private readonly byte[] _bytes;
            private readonly string? _failureCode;

            public FakeManifestSource(string json)
            {
                _bytes = Encoding.UTF8.GetBytes(json);
            }

            public FakeManifestSource(byte[] bytes, string? failureCode = null)
            {
                _bytes = bytes;
                _failureCode = failureCode;
            }

            public string? LastDigest { get; private set; }
            public int Calls { get; private set; }

            public byte[] FetchManifest(string digest)
            {
                Calls++;
                LastDigest = digest;
                if (_failureCode != null)
                {
                    throw new ReleaseManifestSourceException(_failureCode, "fake manifest failure", null);
                }
                return _bytes;
            }
        }

        private sealed class BlockingArtifactSource : IReleaseArtifactSource
        {
            private readonly byte[] _bytes;

            public BlockingArtifactSource(byte[] bytes)
            {
                _bytes = bytes;
                Started = new ManualResetEventSlim(false);
                Continue = new ManualResetEventSlim(false);
            }

            public ManualResetEventSlim Started { get; private set; }
            public ManualResetEventSlim Continue { get; private set; }

            public ReleaseArtifactResponse Open(Uri uri, long offset)
            {
                Started.Set();
                if (!Continue.Wait(5000))
                {
                    throw new ReleaseDownloadException(
                        "TEST_BLOCK_TIMEOUT",
                        "blocking artifact source timed out",
                        null);
                }
                var slice = new byte[_bytes.Length - (int)offset];
                Array.Copy(_bytes, (int)offset, slice, 0, slice.Length);
                return new ReleaseArtifactResponse(
                    new MemoryStream(slice, false),
                    slice.Length,
                    offset > 0 ? 206 : 200,
                    null);
            }
        }

        private sealed class FixtureArtifactSource : IReleaseArtifactSource
        {
            private readonly byte[] _bytes;

            public FixtureArtifactSource(byte[] bytes)
            {
                _bytes = bytes;
            }

            public ReleaseArtifactResponse Open(Uri uri, long offset)
            {
                var slice = new byte[_bytes.Length - (int)offset];
                Array.Copy(_bytes, (int)offset, slice, 0, slice.Length);
                return new ReleaseArtifactResponse(
                    new MemoryStream(slice, false),
                    slice.Length,
                    offset > 0 ? 206 : 200,
                    null);
            }
        }

        private sealed class IntegrityFixture
        {
            private static readonly string MetadataKeyPemName = "metadataPublicKeyPem";
            private static readonly string ManifestKeyPemName = "manifestPublicKeyPem";

            public readonly ReleaseMetadataV1 Metadata;
            public readonly PackageManifestV1 Manifest;
            public readonly object ManifestObject;
            public readonly string ManifestJson;
            public readonly byte[] PackageBytes;
            public readonly ReleaseRootTrust RootTrust;
            public readonly ReleaseKeyring Keyring;
            public readonly string KeyringJson;

            public IntegrityFixture(string manifestPurpose = "package-manifest")
            {
                var fixture = ReadFixture();
                Metadata = ReleaseMetadataCodec.Parse(ToJson(fixture["metadata"]));
                ManifestObject = fixture["manifest"];
                ManifestJson = ToJson(ManifestObject);
                Manifest = PackageManifestCodec.Parse(ManifestJson);
                PackageBytes = Convert.FromBase64String((string)((IDictionary<string, object>)fixture["package"])["bytesBase64"]);

                var rootKey = RSA.Create(3072);
                var metadataKey = DerFromPem((string)fixture[MetadataKeyPemName]);
                var manifestKey = DerFromPem((string)fixture[ManifestKeyPemName]);
                RootTrust = new ReleaseRootTrust
                {
                    Schema = ReleaseTrustConstants.RootTrustSchema,
                    Environment = "test",
                    Roots = new List<ReleaseRootKey>
                    {
                        new ReleaseRootKey
                        {
                            RootKeyId = "root-test-2026",
                            Algorithm = ReleaseTrustConstants.Algorithm,
                            PublicKeySpki = Spki(rootKey),
                            Fingerprint = Fingerprint(rootKey),
                            Purpose = "release-keyring",
                            Status = "active",
                            ValidFrom = "2026-01-01T00:00:00Z",
                            ValidTo = "2028-01-01T00:00:00Z"
                        }
                    }
                };
                Keyring = BuildKeyring(rootKey, metadataKey, manifestKey, manifestPurpose);
                KeyringJson = KeyringToJson(Keyring);
            }

            private static string KeyringToJson(ReleaseKeyring keyring)
            {
                var keys = new List<Dictionary<string, object>>();
                foreach (var key in keyring.Keys)
                {
                    keys.Add(new Dictionary<string, object>
                    {
                        { "keyId", key.KeyId },
                        { "algorithm", key.Algorithm },
                        { "publicKeySpki", key.PublicKeySpki },
                        { "fingerprint", key.Fingerprint },
                        { "purpose", key.Purpose },
                        { "status", key.Status },
                        { "validFrom", key.ValidFrom },
                        { "validTo", key.ValidTo },
                        { "revokedAt", key.RevokedAt },
                        { "revokedReason", key.RevokedReason }
                    });
                }
                var root = new Dictionary<string, object>
                {
                    { "schema", keyring.Schema },
                    { "version", keyring.Version },
                    { "environment", keyring.Environment },
                    { "generatedAt", keyring.GeneratedAt },
                    { "rootKeyId", keyring.RootKeyId },
                    { "keys", keys },
                    {
                        "rootSignature", new Dictionary<string, object>
                        {
                            { "keyId", keyring.RootSignatureKeyId },
                            { "algorithm", keyring.RootSignatureAlgorithm },
                            { "value", keyring.RootSignatureValue }
                        }
                    }
                };
                return ToJson(root);
            }

            private static ReleaseKeyring BuildKeyring(
                RSA rootKey,
                byte[] metadataKey,
                byte[] manifestKey,
                string manifestPurpose)
            {
                var keys = new List<ReleaseKeyringKey>
                {
                    new ReleaseKeyringKey
                    {
                        KeyId = "release-test-2026-11",
                        Algorithm = ReleaseTrustConstants.Algorithm,
                        PublicKeySpki = Spki(metadataKey),
                        Fingerprint = Fingerprint(metadataKey),
                        Purpose = ReleaseTrustConstants.MetadataPurpose,
                        Status = "active",
                        ValidFrom = "2026-01-01T00:00:00Z",
                        ValidTo = "2028-01-01T00:00:00Z"
                    },
                    new ReleaseKeyringKey
                    {
                        KeyId = "release-test-2026-12",
                        Algorithm = ReleaseTrustConstants.Algorithm,
                        PublicKeySpki = Spki(manifestKey),
                        Fingerprint = Fingerprint(manifestKey),
                        Purpose = manifestPurpose,
                        Status = "active",
                        ValidFrom = "2026-01-01T00:00:00Z",
                        ValidTo = "2028-01-01T00:00:00Z"
                    }
                };
                var keyring = new ReleaseKeyring
                {
                    Schema = ReleaseTrustConstants.KeyringSchema,
                    Version = 1,
                    Environment = "test",
                    GeneratedAt = "2026-11-29T00:00:00Z",
                    RootKeyId = "root-test-2026",
                    Keys = keys,
                    RootSignatureKeyId = "root-test-2026",
                    RootSignatureAlgorithm = ReleaseTrustConstants.Algorithm,
                    RootSignatureValue = new string('A', 43)
                };
                keyring.RootSignatureValue = ModuleBase64Url.Encode(
                    rootKey.SignData(
                        ReleaseKeyringCodec.Canonicalize(keyring),
                        HashAlgorithmName.SHA256,
                        RSASignaturePadding.Pss));
                return keyring;
            }

            private static byte[] DerFromPem(string pem)
            {
                var lines = pem.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var payload = new StringBuilder();
                foreach (var line in lines)
                {
                    if (line.StartsWith("-----", StringComparison.Ordinal)) continue;
                    payload.Append(line.Trim());
                }
                return Convert.FromBase64String(payload.ToString());
            }

            private static string Spki(RSA rsa)
            {
                return Spki(rsa.ExportParameters(false));
            }

            private static string Spki(RSAParameters parameters)
            {
                return Spki(SubjectPublicKeyInfo(parameters));
            }

            private static string Spki(byte[] der)
            {
                return ModuleBase64Url.Encode(der);
            }

            private static string Fingerprint(RSA rsa)
            {
                return Fingerprint(rsa.ExportParameters(false));
            }

            private static string Fingerprint(RSAParameters parameters)
            {
                return Fingerprint(SubjectPublicKeyInfo(parameters));
            }

            private static string Fingerprint(byte[] der)
            {
                using (var sha = SHA256.Create())
                {
                    return ModuleBase64Url.Encode(sha.ComputeHash(der));
                }
            }

            private static byte[] SubjectPublicKeyInfo(RSAParameters parameters)
            {
                var algorithm = DerSequence(Concat(
                    new byte[] { 0x06, 0x09, 0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x01, 0x01, 0x01 },
                    new byte[] { 0x05, 0x00 }));
                var publicKey = DerSequence(Concat(
                    DerInteger(parameters.Modulus),
                    DerInteger(parameters.Exponent)));
                var bitString = Concat(
                    new byte[] { 0x03 },
                    DerLength(publicKey.Length + 1),
                    new byte[] { 0x00 },
                    publicKey);
                return DerSequence(Concat(algorithm, bitString));
            }

            private static byte[] DerInteger(byte[] value)
            {
                var first = 0;
                while (first < value.Length - 1 && value[first] == 0) first++;
                var payload = new byte[value.Length - first];
                Buffer.BlockCopy(value, first, payload, 0, payload.Length);
                if ((payload[0] & 0x80) != 0) payload = Concat(new byte[] { 0x00 }, payload);
                return Concat(new byte[] { 0x02 }, DerLength(payload.Length), payload);
            }

            private static byte[] DerSequence(byte[] payload)
            {
                return Concat(new byte[] { 0x30 }, DerLength(payload.Length), payload);
            }

            private static byte[] DerLength(int length)
            {
                if (length < 0x80) return new byte[] { (byte)length };
                var bytes = new List<byte>();
                var value = length;
                while (value > 0)
                {
                    bytes.Insert(0, (byte)(value & 0xff));
                    value >>= 8;
                }
                var result = Concat(new byte[] { (byte)(0x80 | bytes.Count) }, ToArray(bytes));
                return result;
            }

            private static byte[] ToArray(List<byte> values)
            {
                var result = new byte[values.Count];
                for (var index = 0; index < values.Count; index++) result[index] = values[index];
                return result;
            }

            private static byte[] Concat(byte[] left, byte[] right)
            {
                var result = new byte[left.Length + right.Length];
                Buffer.BlockCopy(left, 0, result, 0, left.Length);
                Buffer.BlockCopy(right, 0, result, left.Length, right.Length);
                return result;
            }

            private static byte[] Concat(byte[] first, byte[] second, byte[] third, params byte[][] rest)
            {
                var parts = new List<byte[]> { first, second, third };
                if (rest != null) parts.AddRange(rest);
                var length = 0;
                foreach (var part in parts) length += part.Length;
                var result = new byte[length];
                var offset = 0;
                foreach (var part in parts)
                {
                    Buffer.BlockCopy(part, 0, result, offset, part.Length);
                    offset += part.Length;
                }
                return result;
            }

            private static IDictionary<string, object> ReadFixture()
            {
                var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestData", "release-signature-v1.json");
                return (IDictionary<string, object>)Serializer.DeserializeObject(
                    File.ReadAllText(path, Encoding.UTF8));
            }

            private static string ToJson(object value)
            {
                return Serializer.Serialize(value);
            }
        }
    }
}

