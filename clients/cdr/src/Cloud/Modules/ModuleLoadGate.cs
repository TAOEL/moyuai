using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
    // T4-06：任何可变目录里的模块程序集在 LoadFrom 之前必须经过这里。
    // 校验顺序：安装记录 -> 原始 package hash -> Manifest 签名/keyring -> 单个 DLL hash。
    public static class ModuleLoadGate
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static string VerifyInstalledAssembly(
            string installDirectory,
            string relativeAssemblyPath,
            string keyringPath,
            string rootKeysPath,
            DateTime now)
        {
            if (string.IsNullOrWhiteSpace(installDirectory)) throw Invalid("install directory is required");
            var trust = ModuleTrustStore.LoadFromFiles(keyringPath, rootKeysPath, now);
            return VerifyWithTrust(installDirectory, relativeAssemblyPath, trust, now);
        }

        // T4-06：宿主启动优先走缓存新鲜度门禁；缓存缺失/超期/时钟回拨都拒绝，
        // 不退回“无缓存就直接信任 keyring 文件”。
        public static string VerifyInstalledAssemblyFromCache(
            string installDirectory,
            string relativeAssemblyPath,
            string cachePath,
            string rootKeysPath,
            bool installed,
            DateTime now)
        {
            if (string.IsNullOrWhiteSpace(installDirectory)) throw Invalid("install directory is required");
            var cached = new ModuleKeyringCache().LoadCached(cachePath, rootKeysPath, installed, now);
            return VerifyWithTrust(installDirectory, relativeAssemblyPath, cached.Trust, now);
        }

        private static string VerifyWithTrust(
            string installDirectory,
            string relativeAssemblyPath,
            ModuleTrustStore trust,
            DateTime now)
        {
            var root = Path.GetFullPath(installDirectory);
            var manifestPath = Path.Combine(root, "module.manifest.json");
            var packagePath = Path.Combine(root, "package.zip");
            var recordPath = Path.Combine(root, "install-record.json");
            if (!File.Exists(manifestPath) || !File.Exists(packagePath) || !File.Exists(recordPath))
            {
                throw Invalid("installed module is missing manifest, package or install record");
            }
            var manifest = ModuleManifestCodec.Parse(File.ReadAllText(manifestPath, Utf8NoBom));
            var packageBytes = File.ReadAllBytes(packagePath);
            trust.Verify(manifest, packageBytes, now);
            var record = ParseRecord(File.ReadAllText(recordPath, Utf8NoBom));
            var expected = FindFileHash(record, relativeAssemblyPath);
            if (expected == null) throw Invalid("assembly is not listed in install record");
            var assemblyPath = Path.GetFullPath(Path.Combine(root, relativeAssemblyPath.Replace('/', Path.DirectorySeparatorChar)));
            if (!assemblyPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(assemblyPath))
            {
                throw Invalid("assembly path is invalid or missing");
            }
            var actual = ModuleHashes.Sha256Hex(File.ReadAllBytes(assemblyPath));
            if (!string.Equals(actual, expected, StringComparison.Ordinal))
            {
                throw new ModuleTrustException("MODULE_INSTALLED_FILE_TAMPERED", "installed assembly hash does not match install record");
            }
            return assemblyPath;
        }

        public static string ReadInstalledVersion(string installDirectory)
        {
            var record = ParseRecord(File.ReadAllText(Path.Combine(installDirectory, "install-record.json"), Utf8NoBom));
            return ReadString(record, "version");
        }

        private static IDictionary<string, object> ParseRecord(string json)
        {
            var parsed = Serializer.DeserializeObject(json) as IDictionary<string, object>;
            if (parsed == null) throw Invalid("install record is not an object");
            if (ReadString(parsed, "schema") != "moyu.module.install-record.v1") throw Invalid("install record schema is invalid");
            if (!parsed.ContainsKey("files") || !(parsed["files"] is object[])) throw Invalid("install record files are missing");
            return parsed;
        }

        private static string FindFileHash(IDictionary<string, object> record, string relativePath)
        {
            var normalized = relativePath.Replace('\\', '/');
            foreach (var raw in (object[])record["files"])
            {
                var item = raw as IDictionary<string, object>;
                if (item == null) continue;
                if (string.Equals(ReadString(item, "path"), normalized, StringComparison.Ordinal))
                {
                    return ReadString(item, "sha256");
                }
            }
            return null;
        }

        private static string ReadString(IDictionary<string, object> source, string name)
        {
            var value = source != null && source.ContainsKey(name) ? source[name] as string : null;
            if (string.IsNullOrWhiteSpace(value)) throw Invalid(name + " is missing");
            return value;
        }

        private static ModuleTrustException Invalid(string message)
        {
            return new ModuleTrustException("MODULE_LOAD_GATE_REJECTED", message);
        }
    }
}
