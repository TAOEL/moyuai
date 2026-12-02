using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
    // T4-06：任何可变目录里的模块程序集在 LoadFrom 之前必须经过这里。
    // 信任顺序：内置根 -> keyring rootSignature -> Manifest PSS -> package hash
    // -> package.zip 内文件 hash -> 磁盘文件 hash。install-record 只核对安装状态。
    public static class ModuleLoadGate
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        // 生产入口：根公钥只来自 ModuleRootTrust 的内置/受保护材料。
        public static string VerifyInstalledAssemblyFromCache(
            string installDirectory,
            string relativeAssemblyPath,
            string cachePath,
            bool installed,
            DateTime now)
        {
            if (string.IsNullOrWhiteSpace(installDirectory)) throw Invalid("install directory is required");
            var cached = new ModuleKeyringCache().LoadCached(cachePath, installed, now);
            return VerifyWithTrust(installDirectory, relativeAssemblyPath, cached.Trust, now);
        }

        // 供测试/宿主工具使用已经验过根签名的 trust 对象；生产根仍只能由
        // ModuleTrustStore.LoadFromProductionRoots 提供，不存在接收任意 root 文件的公开入口。
        public static string VerifyInstalledAssemblyWithTrust(
            string installDirectory,
            string relativeAssemblyPath,
            ModuleTrustStore trust,
            DateTime now)
        {
            if (string.IsNullOrWhiteSpace(installDirectory)) throw Invalid("install directory is required");
            if (trust == null) throw Invalid("trust store is required");
            return VerifyWithTrust(installDirectory, relativeAssemblyPath, trust, now);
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
            // 已安装版本按 manifest.signedAt 判断密钥有效期，允许 retired 密钥
            // 继续验证有效期内签出的旧包；运行中吊销仍由 ModuleRuntimeGuard 拦截。
            trust.Verify(manifest, packageBytes, now, ModuleVerificationPurpose.Installed);
            var index = ModulePackageIndex.Load(packageBytes);
            ValidateInstallState(recordPath, manifest, index);

            var normalized = NormalizeAssemblyPath(relativeAssemblyPath);
            var requirement = index.Requirement(normalized);
            var assemblyPath = ResolveAssemblyPath(root, normalized);
            VerifyFile(assemblyPath, requirement);

            // .NET 正常查找会从主 DLL 同目录自动探测依赖；先把该目录下所有 DLL
            // 与签名包核对，未列入或哈希不符的 DLL 会使整次加载拒绝。
            VerifyNormalLookupDirectory(root, Path.GetDirectoryName(normalized), index);
            return assemblyPath;
        }

        private static void ValidateInstallState(string recordPath, ModuleManifestV1 manifest, ModulePackageIndex index)
        {
            var record = ParseRecord(File.ReadAllText(recordPath, Utf8NoBom));
            if (!string.Equals(ReadString(record, "moduleKey"), manifest.ModuleId, StringComparison.Ordinal) ||
                !string.Equals(ReadString(record, "version"), manifest.Version, StringComparison.Ordinal))
            {
                throw Invalid("install record does not match manifest module/version");
            }
            var listed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var raw in (object[])record["files"])
            {
                var item = raw as IDictionary<string, object>;
                if (item == null) throw Invalid("install record file entry is invalid");
                var path = NormalizeAssemblyPath(ReadString(item, "path"));
                if (!index.Contains(path)) throw Invalid("install record contains an unsigned file: " + path);
                if (!listed.Add(path)) throw Invalid("install record contains a duplicate file: " + path);
            }
            foreach (var path in index.DllPaths())
            {
                if (!listed.Contains(path)) throw Invalid("install record is missing signed DLL: " + path);
            }
        }

        private static void VerifyNormalLookupDirectory(
            string root,
            string relativeDirectory,
            ModulePackageIndex index)
        {
            var directoryRelative = string.IsNullOrEmpty(relativeDirectory) ? string.Empty : relativeDirectory.Replace('\\', '/');
            var directory = directoryRelative.Length == 0
                ? root
                : Path.GetFullPath(Path.Combine(root, directoryRelative.Replace('/', Path.DirectorySeparatorChar)));
            if (!directory.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(directory))
            {
                throw Invalid("assembly directory is invalid or missing");
            }
            foreach (var file in Directory.GetFiles(directory, "*.dll", SearchOption.TopDirectoryOnly))
            {
                var relative = directoryRelative.Length == 0
                    ? Path.GetFileName(file)
                    : directoryRelative + "/" + Path.GetFileName(file);
                var normalized = NormalizeAssemblyPath(relative);
                VerifyFile(file, index.Requirement(normalized));
            }
        }

        private static void VerifyFile(string assemblyPath, ModulePackageFile requirement)
        {
            if (string.IsNullOrWhiteSpace(assemblyPath) || !File.Exists(assemblyPath))
            {
                throw Invalid("assembly path is invalid or missing");
            }
            var info = new FileInfo(assemblyPath);
            if (info.Length != requirement.SizeBytes)
            {
                throw new ModuleTrustException(
                    "MODULE_INSTALLED_FILE_TAMPERED",
                    "installed assembly size does not match signed package");
            }
            var actual = ModuleHashes.Sha256Hex(File.ReadAllBytes(assemblyPath));
            if (!string.Equals(actual, requirement.Sha256, StringComparison.Ordinal))
            {
                throw new ModuleTrustException(
                    "MODULE_INSTALLED_FILE_TAMPERED",
                    "installed assembly hash does not match signed package");
            }
        }

        private static string ResolveAssemblyPath(string root, string relativePath)
        {
            var assemblyPath = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            if (!assemblyPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw Invalid("assembly path escapes install directory");
            }
            return assemblyPath;
        }

        private static string NormalizeAssemblyPath(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath)) throw Invalid("assembly path is empty");
            var normalized = relativePath.Replace('\\', '/');
            if (normalized.StartsWith("/", StringComparison.Ordinal) || normalized.Contains(":/"))
            {
                throw Invalid("assembly path must be relative");
            }
            var parts = normalized.Split('/');
            foreach (var part in parts)
            {
                if (string.IsNullOrEmpty(part) || part == "." || part == "..")
                {
                    throw Invalid("assembly path is ambiguous");
                }
            }
            return string.Join("/", parts);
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
