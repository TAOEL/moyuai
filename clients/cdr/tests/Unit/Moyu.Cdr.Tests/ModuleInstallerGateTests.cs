using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud.Modules;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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
            string? revokedReason = null)
        {
            var root = Path.Combine(Path.GetTempPath(), "t4-06-install-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            using (var zipStream = new MemoryStream())
            {
                using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, true))
                {
                    var entry = archive.CreateEntry(dllName, CompressionLevel.Fastest);
                    using (var output = entry.Open()) output.Write(dllBytes, 0, dllBytes.Length);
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
                        GeneratedAt = "2026-11-27T00:00:00Z",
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
                                ValidFrom = "2026-01-01T00:00:00Z",
                                ValidTo = "2027-12-31T23:59:59Z",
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
                            MinHostVersion = "1.0.0",
                            MinBridgeVersion = "0.1.0",
                            Platform = "windows",
                            Arch = "x64"
                        },
                        PackageFormat = "zip",
                        PackageHash = packageHash,
                        PackageSize = zip.Length,
                        SignedAt = "2026-11-27T00:00:00Z",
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

        [TestMethod]
        public void InstallerWritesVerifiedPackageAndGateRejectsTamperedAssembly()
        {
            var dll = Encoding.UTF8.GetBytes("not a real assembly, only a hash fixture");
            var package = CreatePackage("module.test.install", "1.0.0", "Moyu.Cdr.Host.dll", dll);
            var manifest = ModuleManifestCodec.Parse(package.ManifestJson);
            var trust = ModuleTrustStore.LoadFromFiles(package.KeyringPath, package.RootKeysPath, new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));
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
            var verifiedPath = ModuleLoadGate.VerifyInstalledAssembly(
                installed.InstallDirectory,
                "Moyu.Cdr.Host.dll",
                package.KeyringPath,
                package.RootKeysPath,
                new DateTime(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc));
            Assert.IsTrue(File.Exists(verifiedPath));
            File.WriteAllBytes(verifiedPath, Encoding.UTF8.GetBytes("tampered"));
            Assert.ThrowsException<ModuleTrustException>(() => ModuleLoadGate.VerifyInstalledAssembly(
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
            var cache = new ModuleKeyringCache();
            cache.SaveAndLoad(cachePath, keyringJson, package.RootKeysPath, now);

            cache.LoadCached(cachePath, package.RootKeysPath, false, now.AddDays(6));
            Assert.ThrowsException<ModuleTrustException>(() =>
                cache.LoadCached(cachePath, package.RootKeysPath, false, now.AddDays(8)));
            cache.LoadCached(cachePath, package.RootKeysPath, true, now.AddDays(29));
            Assert.ThrowsException<ModuleTrustException>(() =>
                cache.LoadCached(cachePath, package.RootKeysPath, true, now.AddDays(31)));
            Assert.ThrowsException<ModuleTrustException>(() =>
                cache.LoadCached(cachePath, package.RootKeysPath, false, now.AddMinutes(-10)));

            File.WriteAllText(cachePath, "{}", Utf8NoBom);
            Assert.ThrowsException<ModuleTrustException>(() =>
                cache.LoadCached(cachePath, package.RootKeysPath, false, now));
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
            var trust = ModuleTrustStore.LoadFromFiles(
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
    }
}
