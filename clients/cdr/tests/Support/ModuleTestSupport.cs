using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Moyu.Cdr.Cloud.Modules;

#nullable disable

namespace Moyu.Cdr.Tests.Support
{
    // 只存在于 tests/Support 的隔离测试装配；生产程序集不包含从任意 root 文件
    // 加载信任的入口。这里先用临时根验 keyring 根签名，再通过私有构造器得到
    // 一个真实的 ModuleTrustStore，后续仍走生产门禁代码。
    public static class ModuleTestTrust
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static ModuleTrustStore Create(string keyringPath, string rootKeysPath, DateTime now)
        {
            var keyring = ModuleKeyringCodec.Parse(File.ReadAllText(keyringPath, Utf8NoBom));
            var roots = ParseRoots(File.ReadAllText(rootKeysPath, Utf8NoBom));
            if (!ModuleKeyringCodec.VerifyRootSignature(keyring, roots))
            {
                throw new ModuleTrustException("MODULE_KEYRING_SIGNATURE_INVALID", "test keyring root signature is invalid");
            }
            var constructor = typeof(ModuleTrustStore).GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(ModuleKeyring) },
                modifiers: null);
            if (constructor == null)
            {
                throw new InvalidOperationException("ModuleTrustStore test constructor is missing");
            }
            return (ModuleTrustStore)constructor.Invoke(new object[] { keyring });
        }

        public static string Verify(
            string installDirectory,
            string relativeAssemblyPath,
            string keyringPath,
            string rootKeysPath,
            DateTime now)
        {
            var trust = Create(keyringPath, rootKeysPath, now);
            return ModuleLoadGate.VerifyInstalledAssemblyWithTrust(
                installDirectory,
                relativeAssemblyPath,
                trust,
                now);
        }

        public static Assembly LoadAssembly(
            string installDirectory,
            string relativeAssemblyPath,
            string keyringPath,
            string rootKeysPath,
            DateTime now)
        {
            var trust = Create(keyringPath, rootKeysPath, now);
            return InstalledModuleLoader.LoadFromTrust(
                installDirectory,
                relativeAssemblyPath,
                trust,
                now);
        }

        public static void EnsureResolver(
            string installDirectory,
            string keyringPath,
            string rootKeysPath,
            DateTime now)
        {
            var trust = Create(keyringPath, rootKeysPath, now);
            InstalledModuleLoader.EnsureAssemblyResolverWithTrust(installDirectory, trust);
        }

        public static ModuleKeyringCache.Result SaveAndLoadCache(
            string cachePath,
            string keyringJson,
            string rootKeysPath,
            DateTime now)
        {
            return (ModuleKeyringCache.Result)InvokeCacheCore(
                "SaveAndLoadCore",
                cachePath,
                keyringJson,
                File.ReadAllText(rootKeysPath, Utf8NoBom),
                now);
        }

        public static ModuleKeyringCache.Result LoadCachedCache(
            string cachePath,
            string rootKeysPath,
            bool installed,
            DateTime now)
        {
            return (ModuleKeyringCache.Result)InvokeCacheCore(
                "LoadCachedCore",
                cachePath,
                File.ReadAllText(rootKeysPath, Utf8NoBom),
                installed,
                now);
        }

        private static object InvokeCacheCore(string methodName, params object[] arguments)
        {
            var method = typeof(ModuleKeyringCache).GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (method == null)
            {
                throw new MissingMethodException(typeof(ModuleKeyringCache).FullName, methodName);
            }
            try
            {
                return method.Invoke(new ModuleKeyringCache(), arguments);
            }
            catch (TargetInvocationException exception) when (exception.InnerException != null)
            {
                // 反射会把业务异常包成 TargetInvocationException；测试断言需要
                // 看到真实的 ModuleTrustException 错误码。
                throw exception.InnerException;
            }
        }

        private static IDictionary<string, string> ParseRoots(string json)
        {
            var parsed = Serializer.DeserializeObject(json) as IDictionary<string, object>;
            if (parsed == null) throw new ModuleTrustException("MODULE_ROOT_KEYS_INVALID", "test roots are not an object");
            var roots = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in parsed)
            {
                var value = pair.Value as string;
                if (string.IsNullOrWhiteSpace(value))
                {
                    throw new ModuleTrustException("MODULE_ROOT_KEYS_INVALID", "test root key is empty");
                }
                roots[pair.Key] = value;
            }
            return roots;
        }
    }

    public sealed class ModuleTestPackageFixture
    {
        public string Root;
        public string InstallDirectory;
        public string KeyringPath;
        public string RootKeysPath;
        public byte[] PackageBytes;
        public string ManifestJson;
        public ModuleTestPackageKey Key;
    }

    // 同一个测试密钥可以签多个版本，用于验证“旧版回退仍由同一 keyring 验签”。
    public sealed class ModuleTestPackageKey
    {
        public RSAParameters ReleaseParameters;
        public RSAParameters RootParameters;
    }

    public sealed class ModuleTestBootstrapFixture
    {
        public string Root;
        public string ModuleDirectory;
        public string BootstrapModuleDirectory;
        public string KeyringPath;
        public string RootKeysPath;
    }

    // 把真实安装产物复制成“随安装包携带的首装载荷”，用于验证首次点击
    // 先验后装、以及 active 未写入时的安全收养。
    public static class ModuleTestBootstrapPackage
    {
        public static ModuleTestBootstrapFixture Build(
            string mainAssemblyPath,
            string outputRoot,
            string moduleKey,
            string version,
            DateTime now)
        {
            var packageRoot = Path.Combine(outputRoot, "fixture-package");
            var package = ModuleTestPackage.Build(
                mainAssemblyPath,
                null,
                packageRoot,
                moduleKey,
                version,
                now,
                "Moyu.Cdr.Host.dll",
                null);
            var bootstrapRoot = Path.Combine(outputRoot, "Addons", "Moyu.Cdr", "bootstrap", "module");
            Directory.CreateDirectory(bootstrapRoot);
            // 首装载荷放独立的 fixture-package 解包结果，不能预先写进安装根的 modules，
            // 否则会绕过真正的首装解包路径。
            foreach (var file in Directory.GetFiles(package.InstallDirectory))
            {
                File.Copy(file, Path.Combine(bootstrapRoot, Path.GetFileName(file)), true);
            }
            return new ModuleTestBootstrapFixture
            {
                Root = outputRoot,
                ModuleDirectory = package.InstallDirectory,
                BootstrapModuleDirectory = bootstrapRoot,
                KeyringPath = package.KeyringPath,
                RootKeysPath = package.RootKeysPath
            };
        }
    }

    // 测试宿主用真实 RSA-PSS、真实 ZIP 和真实 ModuleInstaller 生成安装包；
    // 只放在 tests/Support，不进入生产程序。
    public static class ModuleTestPackage
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static ModuleTestPackageFixture Build(
            string mainAssemblyPath,
            string ancillaryAssemblyPath,
            string outputRoot,
            string moduleKey,
            string version,
            DateTime now,
            string mainEntryName,
            string ancillaryEntryName,
            string keyStatus = "active",
            bool install = true,
            string revokedAt = null,
            string revokedReason = null,
            string signedAt = null,
            string validFrom = null,
            string validTo = null,
            ModuleTestPackageKey packageKey = null)
        {
            if (!File.Exists(mainAssemblyPath)) throw new FileNotFoundError(mainAssemblyPath);
            Directory.CreateDirectory(outputRoot);
            var key = packageKey ?? CreateTestKey();
            var mainName = string.IsNullOrWhiteSpace(mainEntryName)
                ? Path.GetFileName(mainAssemblyPath)
                : mainEntryName;
            var entries = new Dictionary<string, byte[]>
            {
                { mainName, File.ReadAllBytes(mainAssemblyPath) }
            };
            if (!string.IsNullOrWhiteSpace(ancillaryAssemblyPath))
            {
                if (!File.Exists(ancillaryAssemblyPath)) throw new FileNotFoundError(ancillaryAssemblyPath);
                var ancillaryName = string.IsNullOrWhiteSpace(ancillaryEntryName)
                    ? Path.GetFileName(ancillaryAssemblyPath)
                    : ancillaryEntryName;
                entries[ancillaryName] = File.ReadAllBytes(ancillaryAssemblyPath);
            }
            var zip = CreateZip(entries);
            var packageHash = ModuleHashes.Sha256Hex(zip);
            var packageSize = zip.LongLength;
            using var releaseKey = RSA.Create(3072);
            releaseKey.ImportParameters(key.ReleaseParameters);
            using var rootKey = RSA.Create(3072);
            rootKey.ImportParameters(key.RootParameters);
            var releaseSpki = ModuleBase64Url.Encode(Spki(releaseKey.ExportParameters(false)));
            var rootPem = PublicPem(rootKey.ExportParameters(false));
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
                        Fingerprint = Fingerprint(releaseKey.ExportParameters(false)),
                        Status = keyStatus,
                        ValidFrom = validFrom ?? "2026-01-01T00:00:00Z",
                        ValidTo = validTo ?? "2027-12-31T23:59:59Z",
                        RevokedAt = string.Equals(keyStatus, "revoked", StringComparison.Ordinal)
                            ? (revokedAt ?? "2026-11-20T00:00:00Z")
                            : revokedAt,
                        RevokedReason = string.Equals(keyStatus, "revoked", StringComparison.Ordinal)
                            ? (revokedReason ?? "test-revoked")
                            : revokedReason
                    }
                },
                RootSignature = new ModuleRootSignature
                {
                    KeyId = "root-2026",
                    Algorithm = ModuleConstants.Algorithm,
                    Value = "A"
                }
            };
            keyring.RootSignature.Value = ModuleBase64Url.Encode(
                rootKey.SignData(
                    ModuleKeyringCodec.Canonicalize(keyring),
                    HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pss));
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
                PackageSize = packageSize,
                SignedAt = signedAt ?? "2026-11-27T00:00:00Z",
                Algorithm = ModuleConstants.Algorithm,
                KeyId = "release-2026-11",
                Signature = "A"
            };
            manifest.Signature = ModuleBase64Url.Encode(
                releaseKey.SignData(
                    ModuleManifestCodec.Canonicalize(manifest),
                    HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pss));
            var keyringPath = Path.Combine(outputRoot, "keyring.json");
            var rootKeysPath = Path.Combine(outputRoot, "root-keys.json");
            File.WriteAllText(keyringPath, KeyringJson(keyring), Utf8NoBom);
            File.WriteAllText(
                rootKeysPath,
                Serializer.Serialize(new Dictionary<string, object> { { "root-2026", rootPem } }),
                Utf8NoBom);
            var installDirectory = (string)null;
            if (install)
            {
                var result = ModuleInstaller.Install(
                    new DownloadedModulePackage
                    {
                        Bytes = zip,
                        Manifest = manifest,
                        ManifestJson = ManifestJson(manifest)
                    },
                    Path.Combine(outputRoot, "modules"),
                    _ => false,
                    now);
                installDirectory = result.InstallDirectory;
            }
            return new ModuleTestPackageFixture
            {
                Root = outputRoot,
                InstallDirectory = installDirectory,
                KeyringPath = keyringPath,
                RootKeysPath = rootKeysPath,
                PackageBytes = zip,
                ManifestJson = ManifestJson(manifest),
                Key = key
            };
        }

        private static ModuleTestPackageKey CreateTestKey()
        {
            using var releaseKey = RSA.Create(3072);
            using var rootKey = RSA.Create(3072);
            return new ModuleTestPackageKey
            {
                ReleaseParameters = releaseKey.ExportParameters(true),
                RootParameters = rootKey.ExportParameters(true)
            };
        }

        private static byte[] CreateZip(IDictionary<string, byte[]> entries)
        {
            using (var stream = new MemoryStream())
            {
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    foreach (var pair in entries)
                    {
                        var entry = archive.CreateEntry(pair.Key, CompressionLevel.Fastest);
                        using (var output = entry.Open()) output.Write(pair.Value, 0, pair.Value.Length);
                    }
                }
                return stream.ToArray();
            }
        }

        private static string Fingerprint(RSAParameters parameters)
        {
            using (var sha = SHA256.Create())
            {
                return ModuleBase64Url.Encode(sha.ComputeHash(Spki(parameters)));
            }
        }

        private static byte[] Spki(RSAParameters parameters)
        {
            var algorithm = DerSequence(Concat(
                new byte[] { 0x06, 0x09, 0x2a, 0x86, 0x48, 0x86, 0xf7, 0x0d, 0x01, 0x01, 0x01 },
                new byte[] { 0x05, 0x00 }));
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

        private static string PublicPem(RSAParameters parameters)
        {
            var base64 = Convert.ToBase64String(Spki(parameters));
            var builder = new StringBuilder("-----BEGIN PUBLIC KEY-----\n");
            for (var index = 0; index < base64.Length; index += 64)
            {
                builder.Append(base64.Substring(index, Math.Min(64, base64.Length - index))).Append('\n');
            }
            builder.Append("-----END PUBLIC KEY-----");
            return builder.ToString();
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

        private sealed class FileNotFoundError : Exception
        {
            public FileNotFoundError(string path) : base("fixture file is missing: " + path)
            {
            }
        }
    }
}
