using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Moyu.Cdr.Cloud.Modules
{
    public sealed class ModulePackageFile
    {
        public string Path { get; set; }
        public string Sha256 { get; set; }
        public long SizeBytes { get; set; }
    }

    // T4-06：加载门禁的“文件校验值”只能从已验签 package.zip 重新读取。
    // install-record.json 是安装状态记录，不是信任源，不能决定某个 DLL 的预期 hash。
    public sealed class ModulePackageIndex
    {
        private const int MaxEntries = 5000;
        private const long MaxUncompressedBytes = 1024L * 1024L * 1024L;
        private readonly Dictionary<string, ModulePackageFile> _files;

        private ModulePackageIndex(Dictionary<string, ModulePackageFile> files)
        {
            _files = files;
        }

        public static ModulePackageIndex Load(byte[] packageBytes)
        {
            if (packageBytes == null || packageBytes.Length == 0)
            {
                throw Invalid("verified package is empty");
            }
            var files = new Dictionary<string, ModulePackageFile>(StringComparer.Ordinal);
            using (var stream = new MemoryStream(packageBytes, false))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                if (archive.Entries.Count == 0 || archive.Entries.Count > MaxEntries)
                {
                    throw Invalid("zip entry count is out of range");
                }
                long total = 0;
                foreach (var entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    var relative = NormalizeEntryPath(entry.FullName);
                    if (files.ContainsKey(relative))
                    {
                        throw Invalid("zip contains a duplicate file path: " + relative);
                    }
                    total += entry.Length;
                    if (total > MaxUncompressedBytes)
                    {
                        throw Invalid("zip uncompressed size is too large");
                    }
                    var hash = HashEntry(entry);
                    files.Add(relative, new ModulePackageFile
                    {
                        Path = relative,
                        Sha256 = hash,
                        SizeBytes = entry.Length
                    });
                }
            }
            if (files.Count == 0) throw Invalid("zip contains no files");
            return new ModulePackageIndex(files);
        }

        public ModulePackageFile Requirement(string relativePath)
        {
            var normalized = NormalizeLookupPath(relativePath);
            var file = _files.ContainsKey(normalized) ? _files[normalized] : null;
            if (file == null)
            {
                throw new ModuleTrustException(
                    "MODULE_FILE_NOT_SIGNED",
                    "assembly is not listed in the signed package: " + normalized);
            }
            return file;
        }

        public bool Contains(string relativePath)
        {
            return _files.ContainsKey(NormalizeLookupPath(relativePath));
        }

        public IList<string> DllPaths()
        {
            var output = new List<string>();
            foreach (var path in _files.Keys)
            {
                if (path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) output.Add(path);
            }
            return output;
        }

        private static string HashEntry(ZipArchiveEntry entry)
        {
            using (var sha = SHA256.Create())
            {
                using (var sink = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write))
                using (var source = entry.Open())
                {
                    source.CopyTo(sink);
                    sink.FlushFinalBlock();
                }
                var hash = sha.Hash;
                var builder = new StringBuilder(hash.Length * 2);
                foreach (var value in hash) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                return builder.ToString();
            }
        }

        private static string NormalizeEntryPath(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) throw Invalid("zip entry path is empty");
            var name = raw.Replace('\\', '/');
            if (name.StartsWith("/", StringComparison.Ordinal) ||
                name.Contains(":/") ||
                name.Length > 512)
            {
                throw Invalid("zip contains an unsafe path");
            }
            var segments = name.Split('/');
            var normalized = new List<string>();
            foreach (var segment in segments)
            {
                if (string.IsNullOrEmpty(segment) || segment == ".")
                {
                    throw Invalid("zip contains an ambiguous path");
                }
                if (segment == "..") throw Invalid("zip contains a traversing path");
                normalized.Add(segment);
            }
            return string.Join("/", normalized.ToArray());
        }

        private static string NormalizeLookupPath(string relativePath)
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

        private static ModuleTrustException Invalid(string message)
        {
            return new ModuleTrustException("MODULE_PACKAGE_INDEX_INVALID", message);
        }
    }
}
