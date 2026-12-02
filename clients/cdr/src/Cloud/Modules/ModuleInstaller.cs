using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
    public sealed class DownloadedModulePackage
    {
        public byte[] Bytes { get; set; }
        public ModuleManifestV1 Manifest { get; set; }
        public string ManifestJson { get; set; }
    }

    // T4-06：下载器只拿到短时票据，下载后先验 Manifest/keyring/制品 hash，
    // 再把字节交给安装器；它不负责把任何字节写入模块目录。
    public static class ModuleDownloader
    {
        public static DownloadedModulePackage Download(
            CloudApiClient client,
            string accessToken,
            CloudModuleRelease release,
            ModuleTrustStore trust,
            DateTime now)
        {
            if (client == null) throw new ModuleTrustException("MODULE_DOWNLOAD_INVALID", "cloud client is required");
            if (release == null || string.IsNullOrWhiteSpace(release.DownloadTicket))
            {
                throw new ModuleTrustException("MODULE_DOWNLOAD_TICKET_MISSING", "release has no download ticket");
            }
            if (release.DownloadExpiresAt.HasValue && release.DownloadExpiresAt.Value <= now)
            {
                throw new ModuleTrustException("MODULE_DOWNLOAD_TICKET_EXPIRED", "download ticket is expired");
            }
            var manifest = ModuleManifestCodec.Parse(release.ManifestJson);
            if (!string.Equals(manifest.Version, release.Version, StringComparison.Ordinal) ||
                !string.Equals(manifest.PackageHash, release.Sha256, StringComparison.OrdinalIgnoreCase) ||
                manifest.PackageSize != release.SizeBytes)
            {
                throw new ModuleTrustException("MODULE_RELEASE_MISMATCH", "release metadata does not match manifest");
            }
            var bytes = client.DownloadArtifact(accessToken, release.DownloadTicket);
            // 下载/更新属于“新安装”：必须由仍为 active 且当下有效的密钥签发。
            trust.Verify(manifest, bytes, now, ModuleVerificationPurpose.NewInstall);
            return new DownloadedModulePackage
            {
                Bytes = bytes,
                Manifest = manifest,
                ManifestJson = release.ManifestJson
            };
        }
    }

    public sealed class ModuleInstallResult
    {
        public string ModuleKey { get; set; }
        public string Version { get; set; }
        public string InstallDirectory { get; set; }
        public bool RequireHostRestart { get; set; }
    }

    // T4-06：安装器先解压到 staging，验证 zip 路径和总大小，再原子切换目录。
    // 运行中的模块不能覆盖/卸载，必须返回“需要宿主重启”；旧版本移到备份目录
    // 而不是删除，避免不可恢复的数据丢失。
    public static class ModuleInstaller
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private const int MaxEntries = 5000;
        private const long MaxUncompressedBytes = 1024L * 1024L * 1024L;

        public static ModuleInstallResult Install(
            DownloadedModulePackage package,
            string modulesRoot,
            Func<string, bool> isModuleLoaded,
            DateTime now,
            string activeVersion = null)
        {
            if (package == null || package.Bytes == null || package.Manifest == null)
            {
                throw new ModuleTrustException("MODULE_INSTALL_INVALID", "verified package is required");
            }
            if (string.IsNullOrWhiteSpace(modulesRoot))
            {
                throw new ModuleTrustException("MODULE_INSTALL_INVALID", "modules root is required");
            }
            var moduleKey = package.Manifest.ModuleId;
            var version = package.Manifest.Version;
            if (!string.IsNullOrWhiteSpace(activeVersion))
            {
                var comparison = ModuleVersionComparer.Compare(version, activeVersion);
                if (comparison < 0)
                {
                    // 版本倒退会让旧进程/旧缓存重新变“新”；发布方必须递增版本。
                    throw new ModuleTrustException(
                        "MODULE_VERSION_ROLLBACK",
                        "refusing to install a version lower than the active version");
                }
            }
            var packageIndex = ModulePackageIndex.Load(package.Bytes);
            ValidateZip(package.Bytes);
            var root = Path.GetFullPath(modulesRoot);
            var staging = Path.Combine(root, ".staging", moduleKey + "-" + Guid.NewGuid().ToString("N"));
            var target = Path.Combine(root, moduleKey, version);
            if (Directory.Exists(target))
            {
                if (isModuleLoaded != null && isModuleLoaded(moduleKey))
                {
                    throw new ModuleTrustException(
                        "MODULE_INSTALL_REQUIRES_HOST_RESTART",
                        "module is loaded in the current host; restart CorelDRAW before installing");
                }
                // 同版本目录已存在时绝不覆盖：调用方必须先把它当作“文件已落盘、
                // active 未写入”的中断现场，用当前可信清单验证后直接收养。
                throw new ModuleTrustException(
                    "MODULE_VERSION_ALREADY_INSTALLED",
                    "target version directory already exists; validate and adopt instead of overwriting");
            }
            Directory.CreateDirectory(staging);
            try
            {
                var archivePath = Path.Combine(staging, "package.zip");
                File.WriteAllBytes(archivePath, package.Bytes);
                File.WriteAllText(Path.Combine(staging, "module.manifest.json"), package.ManifestJson, Utf8NoBom);
                var files = ExtractAndHash(package.Bytes, staging, packageIndex);
                WriteInstallRecord(staging, moduleKey, version, files, now);

                Directory.CreateDirectory(Path.GetDirectoryName(target));
                Directory.Move(staging, target);
                return new ModuleInstallResult
                {
                    ModuleKey = moduleKey,
                    Version = version,
                    InstallDirectory = target,
                    RequireHostRestart = false
                };
            }
            catch
            {
                // staging 是本进程刚创建的临时目录；失败时只清理它，不触碰用户已有模块。
                TryDeleteDirectory(staging);
                throw;
            }
        }

        private static void ValidateZip(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                if (archive.Entries.Count == 0 || archive.Entries.Count > MaxEntries)
                {
                    throw new ModuleTrustException("MODULE_PACKAGE_INVALID", "zip entry count is out of range");
                }
                long total = 0;
                foreach (var entry in archive.Entries)
                {
                    var name = entry.FullName.Replace('\\', '/');
                    if (name.StartsWith("/", StringComparison.Ordinal) ||
                        name.Contains("../") ||
                        name.Contains(":/") ||
                        name.Length > 512)
                    {
                        throw new ModuleTrustException("MODULE_PACKAGE_INVALID", "zip contains an unsafe path");
                    }
                    total += entry.Length;
                    if (total > MaxUncompressedBytes)
                    {
                        throw new ModuleTrustException("MODULE_PACKAGE_INVALID", "zip uncompressed size is too large");
                    }
                }
            }
        }

        private static IDictionary<string, object> ExtractAndHash(byte[] bytes, string staging, ModulePackageIndex index)
        {
            var files = new List<object>();
            using (var stream = new MemoryStream(bytes))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                var stagingRoot = Path.GetFullPath(staging);
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue; // 目录项
                    var relative = entry.FullName.Replace('\\', '/');
                    var requirement = index.Requirement(relative);
                    var destination = Path.GetFullPath(Path.Combine(stagingRoot, relative));
                    if (!destination.StartsWith(stagingRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new ModuleTrustException("MODULE_PACKAGE_INVALID", "zip entry escapes staging directory");
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    using (var source = entry.Open())
                    using (var output = File.Create(destination))
                    {
                        source.CopyTo(output);
                    }
                    var fileBytes = File.ReadAllBytes(destination);
                    if (fileBytes.LongLength != requirement.SizeBytes ||
                        !string.Equals(ModuleHashes.Sha256Hex(fileBytes), requirement.Sha256, StringComparison.Ordinal))
                    {
                        throw new ModuleTrustException(
                            "MODULE_PACKAGE_INVALID",
                            "extracted file does not match signed package: " + relative);
                    }
                    // install-record 保留文件清单和 hash 便于运维核对，但加载门禁不会
                    // 把这里的 hash 当作信任源；加载时必须从 package.zip 重新计算。
                    files.Add(new Dictionary<string, object>
                    {
                        { "path", requirement.Path },
                        { "sha256", requirement.Sha256 },
                        { "sizeBytes", requirement.SizeBytes }
                    });
                }
            }
            return new Dictionary<string, object> { { "files", files } };
        }

        private static void WriteInstallRecord(string staging, string moduleKey, string version, IDictionary<string, object> files, DateTime now)
        {
            var record = new Dictionary<string, object>
            {
                { "schema", "moyu.module.install-record.v1" },
                { "moduleKey", moduleKey },
                { "version", version },
                { "installedAt", now.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ") },
                { "files", files["files"] }
            };
            File.WriteAllText(Path.Combine(staging, "install-record.json"), Serializer.Serialize(record), Utf8NoBom);
        }

        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
            catch
            {
                // 清理失败不应掩盖原始安装错误。
            }
        }
    }

    // 模块版本只允许向前递增；同版本内容变化必须由发布方重新递增版本，
    // 客户端不允许用“同版本重新安装”覆盖已有文件。
    public static class ModuleVersionComparer
    {
        public static int Compare(string left, string right)
        {
            var leftParts = Split(left);
            var rightParts = Split(right);
            var core = CompareNumeric(leftParts.Core, rightParts.Core);
            if (core != 0) return core;
            if (leftParts.PreRelease.Length == 0 && rightParts.PreRelease.Length == 0) return 0;
            if (leftParts.PreRelease.Length == 0) return 1;
            if (rightParts.PreRelease.Length == 0) return -1;
            var max = Math.Max(leftParts.PreRelease.Length, rightParts.PreRelease.Length);
            for (var index = 0; index < max; index++)
            {
                if (index >= leftParts.PreRelease.Length) return -1;
                if (index >= rightParts.PreRelease.Length) return 1;
                var leftId = leftParts.PreRelease[index];
                var rightId = rightParts.PreRelease[index];
                int leftNumber, rightNumber;
                var leftIsNumber = int.TryParse(leftId, out leftNumber);
                var rightIsNumber = int.TryParse(rightId, out rightNumber);
                if (leftIsNumber && rightIsNumber)
                {
                    if (leftNumber != rightNumber) return leftNumber.CompareTo(rightNumber);
                }
                else if (leftIsNumber != rightIsNumber)
                {
                    return leftIsNumber ? -1 : 1;
                }
                else
                {
                    var text = string.CompareOrdinal(leftId, rightId);
                    if (text != 0) return text < 0 ? -1 : 1;
                }
            }
            return 0;
        }

        private static int CompareNumeric(string[] left, string[] right)
        {
            var max = Math.Max(left.Length, right.Length);
            for (var index = 0; index < max; index++)
            {
                var leftValue = index < left.Length ? int.Parse(left[index]) : 0;
                var rightValue = index < right.Length ? int.Parse(right[index]) : 0;
                if (leftValue != rightValue) return leftValue.CompareTo(rightValue);
            }
            return 0;
        }

        private static VersionParts Split(string version)
        {
            if (string.IsNullOrWhiteSpace(version))
            {
                throw new ModuleTrustException("MODULE_VERSION_INVALID", "module version is empty");
            }
            var value = version.Trim();
            var buildIndex = value.IndexOf('+');
            if (buildIndex >= 0) value = value.Substring(0, buildIndex);
            var preIndex = value.IndexOf('-');
            var core = preIndex >= 0 ? value.Substring(0, preIndex) : value;
            var pre = preIndex >= 0 ? value.Substring(preIndex + 1) : string.Empty;
            var coreParts = core.Split('.');
            if (coreParts.Length == 0 || coreParts.Length > 4) throw Invalid(version);
            foreach (var part in coreParts)
            {
                if (part.Length == 0 || !part.All(char.IsDigit)) throw Invalid(version);
            }
            return new VersionParts
            {
                Core = coreParts,
                PreRelease = pre.Length == 0 ? new string[0] : pre.Split('.')
            };
        }

        private static ModuleTrustException Invalid(string version)
        {
            return new ModuleTrustException("MODULE_VERSION_INVALID", "module version is not semver: " + version);
        }

        private sealed class VersionParts
        {
            public string[] Core;
            public string[] PreRelease;
        }
    }
}
