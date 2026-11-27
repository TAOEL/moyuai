using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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
            trust.Verify(manifest, bytes, now);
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
            DateTime now)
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
            ValidateZip(package.Bytes);
            var root = Path.GetFullPath(modulesRoot);
            var staging = Path.Combine(root, ".staging", moduleKey + "-" + Guid.NewGuid().ToString("N"));
            var target = Path.Combine(root, moduleKey, version);
            Directory.CreateDirectory(staging);
            try
            {
                var archivePath = Path.Combine(staging, "package.zip");
                File.WriteAllBytes(archivePath, package.Bytes);
                File.WriteAllText(Path.Combine(staging, "module.manifest.json"), package.ManifestJson, Utf8NoBom);
                var files = ExtractAndHash(package.Bytes, staging);
                WriteInstallRecord(staging, moduleKey, version, files, now);

                var requireRestart = false;
                if (Directory.Exists(target))
                {
                    if (isModuleLoaded != null && isModuleLoaded(moduleKey))
                    {
                        throw new ModuleTrustException(
                            "MODULE_INSTALL_REQUIRES_HOST_RESTART",
                            "module is loaded in the current host; restart CorelDRAW before installing");
                    }
                    var backup = Path.Combine(root, ".backup", moduleKey + "-" + version + "-" + now.ToString("yyyyMMddHHmmss"));
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    Directory.Move(target, backup);
                    requireRestart = true;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                Directory.Move(staging, target);
                return new ModuleInstallResult
                {
                    ModuleKey = moduleKey,
                    Version = version,
                    InstallDirectory = target,
                    RequireHostRestart = requireRestart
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

        private static IDictionary<string, object> ExtractAndHash(byte[] bytes, string staging)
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
                    files.Add(new Dictionary<string, object>
                    {
                        { "path", relative },
                        { "sha256", ModuleHashes.Sha256Hex(fileBytes) },
                        { "sizeBytes", fileBytes.LongLength }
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
}
