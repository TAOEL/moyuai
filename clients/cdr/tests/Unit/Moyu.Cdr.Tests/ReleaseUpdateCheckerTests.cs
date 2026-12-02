using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Cloud.Releases;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class ReleaseUpdateCheckerTests
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        [TestMethod]
        public void AvailableUpdateIsRootVerifiedAndSigned()
        {
            var trust = new TestTrust();
            var source = new FakeSource(trust.KeyringJson, trust.Latest(trust.Metadata("0.2.0", "25.0.0", "0.1.0")));
            var checker = new ReleaseUpdateChecker(new ReleaseTrustStore(trust.RootTrust), source);

            var result = checker.Check(trust.Now, "0.1.0", "25.0.0");

            Assert.AreEqual(ReleaseUpdateStatus.Available, result.Status);
            Assert.AreEqual("0.2.0", result.LatestVersion);
            Assert.AreEqual(7L, result.ReleaseSequence);
            Assert.AreEqual("/releases/artifacts/sha256/" + trust.PackageSha256 + "/" + trust.PackageFileName, result.DownloadPath);
        }

        [TestMethod]
        public void SameVersionIsUpToDate()
        {
            var trust = new TestTrust();
            var source = new FakeSource(trust.KeyringJson, trust.Latest(trust.Metadata("0.2.0", "25.0.0", "0.1.0")));
            var checker = new ReleaseUpdateChecker(new ReleaseTrustStore(trust.RootTrust), source);

            var result = checker.Check(trust.Now, "0.2.0", "25.0.0");

            Assert.AreEqual(ReleaseUpdateStatus.UpToDate, result.Status);
        }

        [TestMethod]
        public void LowerClientVersionIsMandatoryAndCannotBeSkipped()
        {
            var trust = new TestTrust();
            var source = new FakeSource(
                trust.KeyringJson,
                trust.Latest(trust.Metadata("0.3.0", "25.0.0", "0.3.0")));
            var checker = new ReleaseUpdateChecker(new ReleaseTrustStore(trust.RootTrust), source);

            var result = checker.Check(trust.Now, "0.2.0", "25.0.0");

            Assert.AreEqual(ReleaseUpdateStatus.Mandatory, result.Status);
            Assert.IsNull(source.LastClientVersion);
        }

        [TestMethod]
        public void HostBelowMinimumIsIncompatibleAndNotFoundIsAlsoIncompatible()
        {
            var trust = new TestTrust();
            var source = new FakeSource(
                trust.KeyringJson,
                trust.Latest(trust.Metadata("0.2.0", "25.0.0", "0.1.0")));
            var checker = new ReleaseUpdateChecker(new ReleaseTrustStore(trust.RootTrust), source);
            Assert.AreEqual(
                ReleaseUpdateStatus.Incompatible,
                checker.Check(trust.Now, "0.1.0", "24.0.0").Status);

            var notFound = new FakeSource(trust.KeyringJson, string.Empty);
            notFound.NotFound = true;
            var checker2 = new ReleaseUpdateChecker(new ReleaseTrustStore(trust.RootTrust), notFound);
            Assert.AreEqual(
                ReleaseUpdateStatus.Incompatible,
                checker2.Check(trust.Now, "0.1.0", "25.0.0").Status);
        }

        [TestMethod]
        public void TamperedMetadataSignatureIsRejected()
        {
            var trust = new TestTrust();
            var metadata = trust.Metadata("0.2.0", "25.0.0", "0.1.0");
            metadata["version"] = "0.9.0";
            var source = new FakeSource(trust.KeyringJson, trust.Latest(metadata));
            var checker = new ReleaseUpdateChecker(new ReleaseTrustStore(trust.RootTrust), source);

            AssertCode("RELEASE_METADATA_SIGNATURE_INVALID", () =>
                checker.Check(trust.Now, "0.1.0", "25.0.0"));
        }

        [TestMethod]
        public void KeyringWithBadRootSignatureIsRejected()
        {
            var trust = new TestTrust();
            var otherRoot = new TestTrust();
            var source = new FakeSource(
                trust.KeyringJsonSignedBy(otherRoot.Root),
                trust.Latest(trust.Metadata("0.2.0", "25.0.0", "0.1.0")));
            var checker = new ReleaseUpdateChecker(new ReleaseTrustStore(trust.RootTrust), source);

            AssertCode("RELEASE_KEYRING_SIGNATURE_INVALID", () =>
                checker.Check(trust.Now, "0.1.0", "25.0.0"));
        }

        [TestMethod]
        public void KeyringEnvironmentMustMatchRootTrust()
        {
            var trust = new TestTrust();
            var prodKeyring = trust.KeyringJsonForEnvironment("prod");
            var source = new FakeSource(
                prodKeyring,
                trust.Latest(trust.Metadata("0.2.0", "25.0.0", "0.1.0")));
            var checker = new ReleaseUpdateChecker(new ReleaseTrustStore(trust.RootTrust), source);

            AssertCode("RELEASE_KEYRING_ENVIRONMENT_MISMATCH", () =>
                checker.Check(trust.Now, "0.1.0", "25.0.0"));
        }

        [TestMethod]
        public void ShippedProductionRootTrustIsConfiguredAndRejectsForeignKeyring()
        {
            // T4-09/A：发布包内置的是“本机自签名”的 prod 根公钥，不再是空 roots。
            // 这条测试保护两件事：① 发布包确实带上了信任根（否则在线更新永远失败）；
            // ② 别人的根签出的 keyring 仍然被拒（信任根没有被放宽）。
            var shipped = ReleaseRootTrust.LoadDefault();
            Assert.IsTrue(shipped.Roots.Count >= 1, "shipped root trust must contain at least one root");
            Assert.AreEqual("prod", shipped.Environment);

            var store = new ReleaseTrustStore(shipped);
            var foreign = new TestTrust();
            try
            {
                store.LoadAndVerify(foreign.KeyringJsonForEnvironment("prod"));
                Assert.Fail("keyring signed by a foreign root must be rejected");
            }
            catch (ReleaseContractException exception)
            {
                Assert.AreEqual("RELEASE_KEYRING_SIGNATURE_INVALID", exception.Code);
            }
        }

        [TestMethod]
        public void ExpiredAndFutureMetadataAreRejected()
        {
            var trust = new TestTrust();
            var expired = trust.Metadata(
                "0.2.0", "25.0.0", "0.1.0", expiresAt: "2026-11-29T00:10:00Z");
            var source = new FakeSource(trust.KeyringJson, trust.Latest(expired));
            var checker = new ReleaseUpdateChecker(new ReleaseTrustStore(trust.RootTrust), source);
            AssertCode("RELEASE_METADATA_EXPIRED", () =>
                checker.Check(new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc), "0.1.0", "25.0.0"));

            var future = trust.Metadata(
                "0.2.0", "25.0.0", "0.1.0", signedAt: "2026-12-01T00:00:00Z");
            var source2 = new FakeSource(trust.KeyringJson, trust.Latest(future));
            var checker2 = new ReleaseUpdateChecker(new ReleaseTrustStore(trust.RootTrust), source2);
            AssertCode("RELEASE_METADATA_SIGNED_IN_FUTURE", () =>
                checker2.Check(trust.Now, "0.1.0", "25.0.0"));
        }

        [TestMethod]
        public void MetadataKeyOutsideValidityIsRejected()
        {
            var trust = new TestTrust();
            var keyring = trust.KeyringJsonWithKeyValidity("2027-01-01T00:00:00Z", "2028-01-01T00:00:00Z");
            var source = new FakeSource(
                keyring,
                trust.Latest(trust.Metadata("0.2.0", "25.0.0", "0.1.0")));
            var checker = new ReleaseUpdateChecker(new ReleaseTrustStore(trust.RootTrust), source);

            AssertCode("RELEASE_METADATA_KEY_UNAVAILABLE", () =>
                checker.Check(trust.Now, "0.1.0", "25.0.0"));
        }

        [TestMethod]
        public void KeyringCanonicalizationIsStableAndSortsKeys()
        {
            var trust = new TestTrust();
            var keyring = ReleaseKeyringCodec.Parse(trust.KeyringJson);
            var canonical = Encoding.UTF8.GetString(ReleaseKeyringCodec.Canonicalize(keyring));
            StringAssert.StartsWith(canonical, "MOYU-RELEASE-KEYRING-V1\nschema=moyu.release.keyring.v1\n");
            StringAssert.Contains(canonical, "key=release-test-2026-11|RSA-PSS-SHA256|");
            StringAssert.EndsWith(canonical, "\n");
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

        private sealed class FakeSource : IReleaseFeedSource
        {
            private readonly string _keyring;
            private readonly string _latest;
            public bool NotFound { get; set; }
            public string LastClientVersion { get; private set; } = null!;

            public FakeSource(string keyring, string latest)
            {
                _keyring = keyring;
                _latest = latest;
            }

            public string FetchLatest(string productId, string channel, string hostVersion, string clientVersion)
            {
                LastClientVersion = clientVersion;
                if (NotFound) throw new ReleaseFeedNotFoundException("not found");
                return _latest;
            }

            public string FetchKeyring()
            {
                return _keyring;
            }
        }

        private sealed class TestTrust
        {
            private static readonly string PackageSha = "9e22efb071eb623a11628442ff708443770198743363f7cd31c33b5c230a7662";
            private static readonly string PackageManifestSha = "2e9942a3dfcbe4f2a5dcc75d33a05d0d45b2c8b7fcf7c59b3458b89c3b3d0e11";

            public readonly RSA Root = RSA.Create(3072);
            public readonly RSA MetadataKey = RSA.Create(3072);
            public readonly ReleaseRootTrust RootTrust;
            public readonly DateTime Now = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
            public readonly string PackageFileName = "Moyu.Cdr-Setup-v0.2.0-20261128-000000.exe";
            public readonly string PackageSha256 = PackageSha;
            public readonly string KeyringJson;

            public TestTrust()
            {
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
                            PublicKeySpki = Spki(Root),
                            Fingerprint = Fingerprint(Root),
                            Purpose = "release-keyring",
                            Status = "active",
                            ValidFrom = "2026-01-01T00:00:00Z",
                            ValidTo = "2028-01-01T00:00:00Z"
                        }
                    }
                };
                KeyringJson = BuildKeyring("test", "2026-01-01T00:00:00Z", "2028-01-01T00:00:00Z", Root);
            }

            public string KeyringJsonForEnvironment(string environment)
            {
                return BuildKeyring(environment, "2026-01-01T00:00:00Z", "2028-01-01T00:00:00Z", Root);
            }

            public string KeyringJsonWithKeyValidity(string validFrom, string validTo)
            {
                return BuildKeyring("test", validFrom, validTo, Root);
            }

            public string KeyringJsonSignedBy(RSA signer)
            {
                return BuildKeyring("test", "2026-01-01T00:00:00Z", "2028-01-01T00:00:00Z", signer);
            }

            public IDictionary<string, object> Metadata(
                string version,
                string minHostVersion,
                string minClientVersion,
                string expiresAt = "2027-05-28T00:10:00Z",
                string signedAt = "2026-11-28T00:09:00Z")
            {
                var metadata = new Dictionary<string, object>
                {
                    { "schema", ReleaseConstants.MetadataSchema },
                    { "contractVersion", 1 },
                    { "productId", "prod_moyu" },
                    { "channel", "stable" },
                    { "version", version },
                    { "releaseSequence", 7L },
                    { "publishedAt", "2026-11-28T00:10:00Z" },
                    { "expiresAt", expiresAt },
                    { "signedAt", signedAt },
                    { "minHostVersion", minHostVersion },
                    { "minBridgeVersion", "1.0.0" },
                    { "minClientVersion", minClientVersion },
                    { "packageFormat", "nsis-exe" },
                    { "packageFileName", PackageFileName },
                    { "packageSize", 30L },
                    { "packageSha256", PackageSha256 },
                    {
                        "packageDownloadPath",
                        "/releases/artifacts/sha256/" + PackageSha256 + "/" + PackageFileName
                    },
                    { "packageManifestSha256", PackageManifestSha },
                    { "packageManifestKeyId", "release-test-2026-12" },
                    { "algorithm", ReleaseTrustConstants.Algorithm },
                    { "keyId", "release-test-2026-11" },
                    { "signature", new string('A', 43) }
                };
                var parsed = ReleaseMetadataCodec.Parse(Serializer.Serialize(metadata));
                metadata["signature"] = ModuleBase64Url.Encode(
                    MetadataKey.SignData(
                        ReleaseMetadataCodec.Canonicalize(parsed),
                        HashAlgorithmName.SHA256,
                        RSASignaturePadding.Pss));
                return metadata;
            }

            public string Latest(IDictionary<string, object> metadata)
            {
                return Serializer.Serialize(new Dictionary<string, object>
                {
                    { "metadata", metadata },
                    { "downloadPath", "/releases/artifacts/sha256/" + PackageSha256 + "/" + PackageFileName },
                    { "releaseId", "release-test" },
                    { "publishedAt", "2026-11-28T00:10:00Z" },
                    { "expiresAt", "2027-05-28T00:10:00Z" },
                    { "channel", "stable" },
                    { "version", metadata["version"] }
                });
            }

            private string BuildKeyring(string environment, string keyValidFrom, string keyValidTo, RSA signer)
            {
                var key = new ReleaseKeyringKey
                {
                    KeyId = "release-test-2026-11",
                    Algorithm = ReleaseTrustConstants.Algorithm,
                    PublicKeySpki = Spki(MetadataKey),
                    Fingerprint = Fingerprint(MetadataKey),
                    Purpose = ReleaseTrustConstants.MetadataPurpose,
                    Status = "active",
                    ValidFrom = keyValidFrom,
                    ValidTo = keyValidTo,
                    RevokedAt = null,
                    RevokedReason = null
                };
                var keyring = new ReleaseKeyring
                {
                    Schema = ReleaseTrustConstants.KeyringSchema,
                    Version = 1,
                    Environment = environment,
                    GeneratedAt = "2026-11-29T00:00:00Z",
                    RootKeyId = "root-" + environment + "-2026",
                    Keys = new List<ReleaseKeyringKey> { key },
                    RootSignatureKeyId = "root-" + environment + "-2026",
                    RootSignatureAlgorithm = ReleaseTrustConstants.Algorithm,
                    RootSignatureValue = new string('A', 43)
                };
                var value = ModuleBase64Url.Encode(
                    signer.SignData(
                        ReleaseKeyringCodec.Canonicalize(keyring),
                        HashAlgorithmName.SHA256,
                        RSASignaturePadding.Pss));
                var document = new Dictionary<string, object>
                {
                    { "schema", keyring.Schema },
                    { "version", keyring.Version },
                    { "environment", keyring.Environment },
                    { "generatedAt", keyring.GeneratedAt },
                    { "rootKeyId", keyring.RootKeyId },
                    {
                        "keys",
                        new object[]
                        {
                            new Dictionary<string, object>
                            {
                                { "keyId", key.KeyId },
                                { "algorithm", key.Algorithm },
                                { "publicKeySpki", key.PublicKeySpki },
                                { "fingerprint", key.Fingerprint },
                                { "purpose", key.Purpose },
                                { "status", key.Status },
                                { "validFrom", key.ValidFrom },
                                { "validTo", key.ValidTo },
                                { "revokedAt", "__NULL__" },
                                { "revokedReason", "__NULL__" }
                            }
                        }
                    },
                    {
                        "rootSignature",
                        new Dictionary<string, object>
                        {
                            { "keyId", keyring.RootSignatureKeyId },
                            { "algorithm", keyring.RootSignatureAlgorithm },
                            { "value", value }
                        }
                    }
                };
                return Serializer.Serialize(document).Replace("\"__NULL__\"", "null");
            }

            private static string Spki(RSA rsa)
            {
                return ModuleBase64Url.Encode(SubjectPublicKeyInfo(rsa.ExportParameters(false)));
            }

            private static string Fingerprint(RSA rsa)
            {
                using (var sha = SHA256.Create())
                {
                    return ModuleBase64Url.Encode(sha.ComputeHash(SubjectPublicKeyInfo(rsa.ExportParameters(false))));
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
                return Concat(new byte[] { (byte)(0x80 | bytes.Count) }, ToArray(bytes));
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
        }
    }
}





