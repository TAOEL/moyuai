using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Modules;
using Moyu.Cdr.Tests.Support;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class ModuleInstallerGateTests
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);

        private sealed class SignedPackage
        {
            public byte[] Zip = null!;
            public string ManifestJson = null!;
            public string KeyringPath = null!;
            public string RootKeysPath = null!;
            public string TempRoot = null!;
        }

        private static string Spki(RSA rsa)
        {
            return ModuleBase64Url.Encode(SubjectPublicKeyInfo(rsa.ExportParameters(false)));
        }

        private static string PublicPem(RSA rsa)
        {
            var der = SubjectPublicKeyInfo(rsa.ExportParameters(false));
            var base64 = Convert.ToBase64String(der);
            var builder = new StringBuilder("-----BEGIN PUBLIC KEY-----\n");
            for (var i = 0; i < base64.Length; i += 64)
            {
                builder.Append(base64.Substring(i, Math.Min(64, base64.Length - i))).Append('\n');
            }
            builder.Append("-----END PUBLIC KEY-----");
            return builder.ToString();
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
            // 测试需要把 RSAParameters 导出为 SPKI；.NET Framework 4.8 没有
            // ExportSubjectPublicKeyInfo，所以手写最小 DER（只覆盖 RSA 公钥）。
            var algorithm = DerSequence(Concat(new byte[] { 0x06, 0x09, 0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x01, 0x01, 0x01 }, new byte[] { 0x05, 0x00 }));
            var publicKey = DerSequence(Concat(DerInteger(parameters.Modulus), DerInteger(parameters.Exponent)));
            var bitString = Concat(new byte[] { 0x03 }, DerLength(publicKey.Length + 1), new byte[] { 0x00 }, publicKey);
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
            return Concat(new byte[] { (byte)(0x80 | bytes.Count) }, bytes.ToArray());
        }

        private static byte[] Concat(params byte[][] parts)
        {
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

        private static string ManifestJson(ModuleManifestV1 manifest)
        {
            return Serializer.Serialize(new Dictionary<string, object>
            {
                { "schema", manifest.Schema },
                { "moduleId", manifest.ModuleId },
                { "version", manifest.Version },
                {
                    "hostCompatibility", new Dictionary<string, object>
                    {
                        { "host", manifest.HostCompatibility.Host },
                        { "minHostVersion", manifest.HostCompatibility.MinHostVersion },
                        { "minBridgeVersion", manifest.HostCompatibility.MinBridgeVersion },
                        { "platform", manifest.HostCompatibility.Platform },
                        { "arch", manifest.HostCompatibility.Arch }
                    }
                },
                { "packageFormat", manifest.PackageFormat },
                { "packageHash", manifest.PackageHash },
                { "packageSize", manifest.PackageSize },
                { "signedAt", manifest.SignedAt },
                { "algorithm", manifest.Algorithm },
                { "keyId", manifest.KeyId },
                { "signature", manifest.Signature }
            });
        }

        private static string KeyringJson(ModuleKeyring keyring)
        {
            var keys = new List<object>();
            foreach (var key in keyring.Keys)
            {
                keys.Add(new Dictionary<string, object>
                {
                    { "keyId", key.KeyId },
                    { "algorithm", key.Algorithm },
                    { "publicKeySpki", key.PublicKeySpki },
                    { "fingerprint", key.Fingerprint },
                    { "status", key.Status },
                    { "validFrom", key.ValidFrom },
                    { "validTo", key.ValidTo },
                    { "revokedAt", key.RevokedAt },
                    { "revokedReason", key.RevokedReason }
                });
            }
            return Serializer.Serialize(new Dictionary<string, object>
            {
                { "schema", keyring.Schema },
                { "version", keyring.Version },
                { "generatedAt", keyring.GeneratedAt },
                { "rootKeyId", keyring.RootKeyId },
                { "keys", keys },
                {
                    "rootSignature", new Dictionary<string, object>
                    {
                        { "keyId", keyring.RootSignature.KeyId },
                        { "algorithm", keyring.RootSignature.Algorithm },
                        { "value", keyring.RootSignature.Value }
                    }
                }
            });
        }

        private static SignedPackage CreatePackage(
            string moduleKey,
            string version,
            string dllName,
            byte[] dllBytes,
            string keyStatus = "active",
            string? revokedAt = null,
            string? revokedReason = null,
            IDictionary<string, byte[]>? additionalFiles = null,
            string keyValidFrom = "2026-01-01T00:00:00Z",
            string keyValidTo = "2027-12-31T23:59:59Z",
            string signedAt = "2026-11-27T00:00:00Z",
            string keyringGeneratedAt = "2026-11-27T00:00:00Z")
        {
            var root = Path.Combine(Path.GetTempPath(), "t4-06-install-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            using (var zipStream = new MemoryStream())
            {
                using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, true))
                {
                    var entry = archive.CreateEntry(dllName, CompressionLevel.Fastest);
                    using (var output = entry.Open()) output.Write(dllBytes, 0, dllBytes.Length);
                    if (additionalFiles != null)
                    {
                        foreach (var pair in additionalFiles)
                        {
                            var extra = archive.CreateEntry(pair.Key, CompressionLevel.Fastest);
                            using (var output = extra.Open()) output.Write(pair.Value, 0, pair.Value.Length);
                        }
                    }
                    var trusted = archive.CreateEntry("Trust/keep.txt", CompressionLevel.Fastest);
                    using (var output = trusted.Open()) output.Write(new byte[] { 1, 2, 3 }, 0, 3);
                }
                zipStream.Position = 0;
                var zip = zipStream.ToArray();
                var packageHash = ModuleHashes.Sha256Hex(zip);

                using (var releaseKey = RSA.Create(3072))
                using (var rootKey = RSA.Create(3072))
                {
                    var releaseSpki = Spki(releaseKey);
                    var keyring = new ModuleKeyring
                    {
                        Schema = ModuleConstants.KeyringSchema,
                        Version = 1,
                        GeneratedAt = keyringGeneratedAt,
                        RootKeyId = "root-2026",
                        Keys = new List<ModuleKey>
                        {
                            new ModuleKey
                            {
                                KeyId = "release-2026-11",
                                Algorithm = ModuleConstants.Algorithm,
                                PublicKeySpki = releaseSpki,
                                Fingerprint = Fingerprint(releaseKey),
                                Status = keyStatus,
                                ValidFrom = keyValidFrom,
                                ValidTo = keyValidTo,
                                RevokedAt = revokedAt,
                                RevokedReason = revokedReason
                            }
                        },
                        RootSignature = new ModuleRootSignature
                        {
                            KeyId = "root-2026",
                            Algorithm = ModuleConstants.Algorithm,
                            Value = new string('A', 40)
                        }
                    };
                    keyring.RootSignature.Value = ModuleBase64Url.Encode(
                        rootKey.SignData(ModuleKeyringCodec.Canonicalize(keyring), HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
                    var keyringPath = Path.Combine(root, "keyring.json");
                    var rootsPath = Path.Combine(root, "root-keys.json");
                    File.WriteAllText(keyringPath, KeyringJson(keyring), Utf8NoBom);
                    File.WriteAllText(
                        rootsPath,
                        Serializer.Serialize(new Dictionary<string, object>
                        {
                            { "root-2026", PublicPem(rootKey) }
                        }),
                        Utf8NoBom);

                    var manifest = new ModuleManifestV1
                    {
                        Schema = ModuleConstants.ManifestSchema,
                        ModuleId = moduleKey,
                        Version = version,
                        HostCompatibility = new ModuleHostCompatibility
                        {
                            Host = "cdr",
                            MinHostVersion = "0.1.0",
                            MinBridgeVersion = "0.1.0",
                            Platform = "windows",
                            Arch = "x64"
                        },
                        PackageFormat = "zip",
                        PackageHash = packageHash,
                        PackageSize = zip.Length,
                        SignedAt = signedAt,
                        Algorithm = ModuleConstants.Algorithm,
                        KeyId = "release-2026-11",
                        Signature = new string('A', 40)
                    };
                    manifest.Signature = ModuleBase64Url.Encode(
                        releaseKey.SignData(ModuleManifestCodec.Canonicalize(manifest), HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
                    return new SignedPackage
                    {
                        Zip = zip,
                        ManifestJson = ManifestJson(manifest),
                        KeyringPath = keyringPath,
                        RootKeysPath = rootsPath,
                        TempRoot = root
                    };
                }
            }
        }

        private static ModuleInstallResult Install(SignedPackage package)
        {
            var manifest = ModuleManifestCodec.Parse(package.ManifestJson);
            var modulesRoot = Path.Combine(package.TempRoot, "modules");
            return ModuleInstaller.Install(
                new DownloadedModulePackage
                {
                    Bytes = package.Zip,
                    Manifest = manifest,
                    ManifestJson = package.ManifestJson
                },
                modulesRoot,
                _ => false,
                new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));
        }

        private static string Verify(
            SignedPackage package,
            string installDirectory,
            string relativePath)
        {
            return ModuleTestTrust.Verify(
                installDirectory,
                relativePath,
                package.KeyringPath,
                package.RootKeysPath,
                new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));
        }

        [TestMethod]
        public void LegalPackagePassesMainAndAncillaryGate()
        {
            var main = Encoding.UTF8.GetBytes("main assembly bytes");
            var helper = Encoding.UTF8.GetBytes("ancillary assembly bytes");
            var package = CreatePackage(
                "module.test.load",
                "1.0.0",
                "Moyu.Cdr.Host.dll",
                main,
                additionalFiles: new Dictionary<string, byte[]>
                {
                    { "Moyu.Cdr.Helper.dll", helper },
                    { "Assets/readme.txt", Encoding.UTF8.GetBytes("asset") }
                });
            var installed = Install(package);

            Assert.IsTrue(File.Exists(Verify(package, installed.InstallDirectory, "Moyu.Cdr.Host.dll")));
            Assert.IsTrue(File.Exists(Verify(package, installed.InstallDirectory, "Moyu.Cdr.Helper.dll")));
        }

        [TestMethod]
        public void MainOrAncillaryTamperingIsRejected()
        {
            var main = Encoding.UTF8.GetBytes("main assembly bytes");
            var helper = Encoding.UTF8.GetBytes("ancillary assembly bytes");

            var mainPackage = CreatePackage(
                "module.test.main-tamper",
                "1.0.0",
                "Moyu.Cdr.Host.dll",
                main,
                additionalFiles: new Dictionary<string, byte[]> { { "Moyu.Cdr.Helper.dll", helper } });
            var mainInstall = Install(mainPackage);
            File.WriteAllBytes(Path.Combine(mainInstall.InstallDirectory, "Moyu.Cdr.Host.dll"), Encoding.UTF8.GetBytes("tampered main"));
            Assert.ThrowsException<ModuleTrustException>(() =>
                Verify(mainPackage, mainInstall.InstallDirectory, "Moyu.Cdr.Host.dll"));

            var helperPackage = CreatePackage(
                "module.test.helper-tamper",
                "1.0.0",
                "Moyu.Cdr.Host.dll",
                main,
                additionalFiles: new Dictionary<string, byte[]> { { "Moyu.Cdr.Helper.dll", helper } });
            var helperInstall = Install(helperPackage);
            File.WriteAllBytes(Path.Combine(helperInstall.InstallDirectory, "Moyu.Cdr.Helper.dll"), Encoding.UTF8.GetBytes("tampered helper"));
            Assert.ThrowsException<ModuleTrustException>(() =>
                Verify(helperPackage, helperInstall.InstallDirectory, "Moyu.Cdr.Helper.dll"));
        }

        [TestMethod]
        public void UnlistedDllIsRejectedByNormalLookupAndResolverPath()
        {
            var package = CreatePackage(
                "module.test.unlisted",
                "1.0.0",
                "Moyu.Cdr.Host.dll",
                Encoding.UTF8.GetBytes("main"));
            var installed = Install(package);
            File.WriteAllBytes(
                Path.Combine(installed.InstallDirectory, "Moyu.Cdr.Evil.dll"),
                Encoding.UTF8.GetBytes("unlisted"));

            // .NET 正常查找会探测主 DLL 同目录；门禁必须先拒绝该目录里的未签名 DLL。
            Assert.ThrowsException<ModuleTrustException>(() =>
                Verify(package, installed.InstallDirectory, "Moyu.Cdr.Host.dll"));
            // AssemblyResolve 候选也必须走同一签名包索引。
            Assert.ThrowsException<ModuleTrustException>(() =>
                Verify(package, installed.InstallDirectory, "Moyu.Cdr.Evil.dll"));
        }

        [TestMethod]
        public void InstallRecordCannotOverrideSignedPackageHash()
        {
            var package = CreatePackage(
                "module.test.record",
                "1.0.0",
                "Moyu.Cdr.Host.dll",
                Encoding.UTF8.GetBytes("original"));
            var installed = Install(package);
            var dllPath = Path.Combine(installed.InstallDirectory, "Moyu.Cdr.Host.dll");
            var tampered = Encoding.UTF8.GetBytes("tampered");
            File.WriteAllBytes(dllPath, tampered);
            var recordPath = Path.Combine(installed.InstallDirectory, "install-record.json");
            var record = (IDictionary<string, object>)Serializer.DeserializeObject(File.ReadAllText(recordPath, Utf8NoBom));
            var files = (object[])record["files"];
            foreach (var raw in files)
            {
                var item = (IDictionary<string, object>)raw;
                if ((string)item["path"] == "Moyu.Cdr.Host.dll")
                {
                    // 即使攻击者同步篡改安装记录，门禁仍从 package.zip 取校验值。
                    item["sha256"] = ModuleHashes.Sha256Hex(tampered);
                    item["sizeBytes"] = tampered.Length;
                }
            }
            File.WriteAllText(recordPath, Serializer.Serialize(record), Utf8NoBom);

            Assert.ThrowsException<ModuleTrustException>(() =>
                Verify(package, installed.InstallDirectory, "Moyu.Cdr.Host.dll"));
        }

        [TestMethod]
        public void UntrustedRootAndMissingProductionRootAreRejected()
        {
            var package = CreatePackage(
                "module.test.root",
                "1.0.0",
                "Moyu.Cdr.Host.dll",
                Encoding.UTF8.GetBytes("root fixture"));
            var installed = Install(package);
            var otherRoots = Path.Combine(package.TempRoot, "other-root-keys.json");
            using (var other = RSA.Create(3072))
            {
                File.WriteAllText(
                    otherRoots,
                    Serializer.Serialize(new Dictionary<string, object> { { "root-2026", PublicPem(other) } }),
                    Utf8NoBom);
            }
            Assert.ThrowsException<ModuleTrustException>(() =>
                ModuleTestTrust.Verify(
                    installed.InstallDirectory,
                    "Moyu.Cdr.Host.dll",
                    package.KeyringPath,
                    otherRoots,
                    new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc)));

            Assert.ThrowsException<ModuleTrustException>(() => ModuleRootTrust.LoadProductionRootsJson());
        }

        [TestMethod]
        public void ProductionCacheEntryFailsClosedWithoutBuiltInRoot()
        {
            var package = CreatePackage(
                "module.test.production-root",
                "1.0.0",
                "Moyu.Cdr.Host.dll",
                Encoding.UTF8.GetBytes("production root fixture"));
            var installed = Install(package);
            var cachePath = Path.Combine(package.TempRoot, "cache", "keyring-cache.json");
            var now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
            ModuleTestTrust.SaveAndLoadCache(
                cachePath,
                File.ReadAllText(package.KeyringPath, Utf8NoBom),
                package.RootKeysPath,
                now);

            // 缓存本身有效，但生产入口没有内置根材料时必须在验签前拒绝。
            var exception = Assert.ThrowsException<ModuleTrustException>(() =>
                ModuleLoadGate.VerifyInstalledAssemblyFromCache(
                    installed.InstallDirectory,
                    "Moyu.Cdr.Host.dll",
                    cachePath,
                    true,
                    now));
            Assert.AreEqual("MODULE_ROOT_KEYS_UNAVAILABLE", exception.Code);
        }

        [TestMethod]
        public void VerifiedMainAndAncillaryAssembliesCanBeLoadedAndInvoked()
        {
            var mainPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Moyu.Cdr.Bridge.dll");
            var ancillaryPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Moyu.Cdr.Shared.dll");
            Assert.IsTrue(File.Exists(mainPath), "main assembly fixture is missing");
            Assert.IsTrue(File.Exists(ancillaryPath), "ancillary assembly fixture is missing");
            var package = CreatePackage(
                "module.test.clr",
                "1.0.0",
                "Moyu.Cdr.Bridge.dll",
                File.ReadAllBytes(mainPath),
                additionalFiles: new Dictionary<string, byte[]>
                {
                    { "Moyu.Cdr.Shared.dll", File.ReadAllBytes(ancillaryPath) }
                });
            var installed = Install(package);
            var now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
            var main = ModuleTestTrust.LoadAssembly(
                installed.InstallDirectory,
                "Moyu.Cdr.Bridge.dll",
                package.KeyringPath,
                package.RootKeysPath,
                now);
            var ancillary = ModuleTestTrust.LoadAssembly(
                installed.InstallDirectory,
                "Moyu.Cdr.Shared.dll",
                package.KeyringPath,
                package.RootKeysPath,
                now);

            Assert.IsNotNull(main);
            Assert.IsNotNull(ancillary);
            var method = ancillary.GetType("Moyu.Cdr.Shared.RuntimeStateMapper", true)
                .GetMethod("GetFriendlyErrorMessage", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(method);
            var message = method.Invoke(null, new object[] { "x" });
            Assert.IsNotNull(message);
            Assert.AreNotEqual(string.Empty, message.ToString());
        }

        [TestMethod]
        public void InstallerWritesVerifiedPackageAndGateRejectsTamperedAssembly()
        {
            var dll = Encoding.UTF8.GetBytes("not a real assembly, only a hash fixture");
            var package = CreatePackage("module.test.install", "1.0.0", "Moyu.Cdr.Host.dll", dll);
            var manifest = ModuleManifestCodec.Parse(package.ManifestJson);
            var trust = ModuleTestTrust.Create(package.KeyringPath, package.RootKeysPath, new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));
            trust.Verify(manifest, package.Zip, new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));

            var modulesRoot = Path.Combine(package.TempRoot, "modules");
            var installed = ModuleInstaller.Install(
                new DownloadedModulePackage
                {
                    Bytes = package.Zip,
                    Manifest = manifest,
                    ManifestJson = package.ManifestJson
                },
                modulesRoot,
                _ => false,
                new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));
            var verifiedPath = ModuleTestTrust.Verify(
                installed.InstallDirectory,
                "Moyu.Cdr.Host.dll",
                package.KeyringPath,
                package.RootKeysPath,
                new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));
            Assert.IsTrue(File.Exists(verifiedPath));
            File.WriteAllBytes(verifiedPath, Encoding.UTF8.GetBytes("tampered"));
            Assert.ThrowsException<ModuleTrustException>(() => ModuleTestTrust.Verify(
                installed.InstallDirectory,
                "Moyu.Cdr.Host.dll",
                package.KeyringPath,
                package.RootKeysPath,
                new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc)));
        }

        [TestMethod]
        public void KeyringCacheEnforcesFreshnessAndClockRollback()
        {
            var dll = Encoding.UTF8.GetBytes("cache fixture");
            var package = CreatePackage("module.test.cache", "1.0.0", "Moyu.Cdr.Host.dll", dll);
            var keyringJson = File.ReadAllText(package.KeyringPath, Utf8NoBom);
            var cachePath = Path.Combine(package.TempRoot, "cache", "keyring-cache.json");
            var now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
            ModuleTestTrust.SaveAndLoadCache(cachePath, keyringJson, package.RootKeysPath, now);

            ModuleTestTrust.LoadCachedCache(cachePath, package.RootKeysPath, false, now.AddDays(6));
            Assert.ThrowsException<ModuleTrustException>(() =>
                ModuleTestTrust.LoadCachedCache(cachePath, package.RootKeysPath, false, now.AddDays(8)));
            ModuleTestTrust.LoadCachedCache(cachePath, package.RootKeysPath, true, now.AddDays(29));
            Assert.ThrowsException<ModuleTrustException>(() =>
                ModuleTestTrust.LoadCachedCache(cachePath, package.RootKeysPath, true, now.AddDays(31)));
            Assert.ThrowsException<ModuleTrustException>(() =>
                ModuleTestTrust.LoadCachedCache(cachePath, package.RootKeysPath, false, now.AddMinutes(-10)));

            File.WriteAllText(cachePath, "{}", Utf8NoBom);
            Assert.ThrowsException<ModuleTrustException>(() =>
                ModuleTestTrust.LoadCachedCache(cachePath, package.RootKeysPath, false, now));
        }

        [TestMethod]
        public void RevokedKeyIsRejectedBeforeManifestSignature()
        {
            var dll = Encoding.UTF8.GetBytes("revoked fixture");
            var package = CreatePackage(
                "module.test.revoked",
                "1.0.0",
                "Moyu.Cdr.Host.dll",
                dll,
                "revoked",
                "2026-11-20T00:00:00Z",
                "test-revoked");
            var manifest = ModuleManifestCodec.Parse(package.ManifestJson);
            var trust = ModuleTestTrust.Create(
                package.KeyringPath,
                package.RootKeysPath,
                new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));
            Assert.ThrowsException<ModuleTrustException>(() =>
                trust.Verify(manifest, package.Zip, new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc)));
        }

        [TestMethod]
        public void InstallerRefusesLoadedModuleAndUnsafeZip()
        {
            var dll = Encoding.UTF8.GetBytes("dll-bytes");
            var package = CreatePackage("module.test.install", "1.0.0", "Moyu.Cdr.Host.dll", dll);
            var manifest = ModuleManifestCodec.Parse(package.ManifestJson);
            var root = Path.Combine(package.TempRoot, "modules");
            Directory.CreateDirectory(Path.Combine(root, manifest.ModuleId, manifest.Version));
            Assert.ThrowsException<ModuleTrustException>(() => ModuleInstaller.Install(
                new DownloadedModulePackage { Bytes = package.Zip, Manifest = manifest, ManifestJson = package.ManifestJson },
                root,
                _ => true,
                DateTime.UtcNow));

            using (var output = new MemoryStream())
            {
                using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
                {
                    var entry = archive.CreateEntry("../escape.dll", CompressionLevel.Fastest);
                    using (var stream = entry.Open()) stream.Write(dll, 0, dll.Length);
                }
                output.Position = 0;
                Assert.ThrowsException<ModuleTrustException>(() => ModuleInstaller.Install(
                    new DownloadedModulePackage
                    {
                        Bytes = output.ToArray(),
                        Manifest = manifest,
                        ManifestJson = package.ManifestJson
                    },
                    Path.Combine(package.TempRoot, "unsafe"),
                    _ => false,
                    DateTime.UtcNow));
            }
        }

        [TestMethod]
        public void RetiredKeyCanVerifyOldPackageBySignedAtButCannotBeUsedForNewInstall()
        {
            var dll = Encoding.UTF8.GetBytes("retired key fixture");
            var package = CreatePackage(
                "module.test.retired",
                "1.0.0",
                "Moyu.Cdr.Host.dll",
                dll,
                keyStatus: "retired",
                keyValidFrom: "2026-01-01T00:00:00Z",
                keyValidTo: "2026-02-01T00:00:00Z",
                signedAt: "2026-01-15T00:00:00Z");
            var manifest = ModuleManifestCodec.Parse(package.ManifestJson);
            var now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
            var trust = ModuleTestTrust.Create(package.KeyringPath, package.RootKeysPath, now);

            // 密钥现在早已过期，但旧包 signedAt 落在有效期内：已安装版本允许加载。
            trust.Verify(manifest, package.Zip, now, ModuleVerificationPurpose.Installed);
            Assert.ThrowsException<ModuleTrustException>(() =>
                trust.Verify(manifest, package.Zip, now, ModuleVerificationPurpose.NewInstall));
        }

        [TestMethod]
        public void CacheRejectsSameVersionWithDifferentContentAndStaleGeneratedAt()
        {
            var first = CreatePackage("module.test.cache-a", "1.0.0", "Moyu.Cdr.Host.dll",
                Encoding.UTF8.GetBytes("cache-a"));
            var second = CreatePackage("module.test.cache-b", "1.0.0", "Moyu.Cdr.Host.dll",
                Encoding.UTF8.GetBytes("cache-b"));
            var cachePath = Path.Combine(first.TempRoot, "cache", "keyring-cache.json");
            var now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
            ModuleTestTrust.SaveAndLoadCache(cachePath, File.ReadAllText(first.KeyringPath, Utf8NoBom), first.RootKeysPath, now);
            Assert.ThrowsException<ModuleTrustException>(() =>
                ModuleTestTrust.SaveAndLoadCache(
                    cachePath,
                    File.ReadAllText(second.KeyringPath, Utf8NoBom),
                    second.RootKeysPath,
                    now));

            var oldGenerated = CreatePackage(
                "module.test.cache-old",
                "1.0.0",
                "Moyu.Cdr.Host.dll",
                Encoding.UTF8.GetBytes("cache-old"),
                keyringGeneratedAt: "2026-01-01T00:00:00Z",
                signedAt: "2026-01-01T00:00:00Z");
            var oldCachePath = Path.Combine(oldGenerated.TempRoot, "cache", "keyring-cache.json");
            ModuleTestTrust.SaveAndLoadCache(
                oldCachePath,
                File.ReadAllText(oldGenerated.KeyringPath, Utf8NoBom),
                oldGenerated.RootKeysPath,
                now);
            Assert.ThrowsException<ModuleTrustException>(() =>
                ModuleTestTrust.LoadCachedCache(oldCachePath, oldGenerated.RootKeysPath, false, now));
        }

        [TestMethod]
        public void SameVersionContentRefreshUpdatesFetchedAtWithoutChangingGeneratedAt()
        {
            var package = CreatePackage("module.test.refresh", "1.0.0", "Moyu.Cdr.Host.dll",
                Encoding.UTF8.GetBytes("refresh"));
            var cachePath = Path.Combine(package.TempRoot, "cache", "keyring-cache.json");
            var now = new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);
            var keyringJson = File.ReadAllText(package.KeyringPath, Utf8NoBom);
            var first = ModuleTestTrust.SaveAndLoadCache(cachePath, keyringJson, package.RootKeysPath, now);
            var second = ModuleTestTrust.SaveAndLoadCache(cachePath, keyringJson, package.RootKeysPath, now.AddHours(1));
            Assert.AreEqual(first.GeneratedAt, second.GeneratedAt);
            Assert.IsTrue(second.FetchedAt > first.FetchedAt);
            ModuleTestTrust.LoadCachedCache(cachePath, package.RootKeysPath, false, now.AddDays(6));
        }

        [TestMethod]
        public void InstallerRejectsVersionRollbackBeforeWritingFiles()
        {
            var package = CreatePackage("module.test.rollback", "1.0.0", "Moyu.Cdr.Host.dll",
                Encoding.UTF8.GetBytes("rollback"));
            var manifest = ModuleManifestCodec.Parse(package.ManifestJson);
            var root = Path.Combine(package.TempRoot, "modules");
            Assert.ThrowsException<ModuleTrustException>(() => ModuleInstaller.Install(
                new DownloadedModulePackage
                {
                    Bytes = package.Zip,
                    Manifest = manifest,
                    ManifestJson = package.ManifestJson
                },
                root,
                _ => false,
                DateTime.UtcNow,
                "2.0.0"));
            Assert.IsFalse(Directory.Exists(Path.Combine(root, manifest.ModuleId, manifest.Version)));
        }
    }
}
