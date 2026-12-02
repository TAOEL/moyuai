using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Releases
{
    public static class PackageManifestCodec
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly Regex WindowsForbidden = new Regex(@"[<>:""|?*\u0000-\u001F]", RegexOptions.CultureInvariant);
        private static readonly Regex WindowsReserved =
            new Regex(@"^(con|prn|aux|nul|com[1-9]|lpt[1-9])(?:\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        // 与服务端 DANGEROUS_EXTENSIONS 保持完全一致：多一个或少一个都会让
        // “同一份清单两端结论不同”，这是安装门禁不能接受的差异。
        private static readonly HashSet<string> DangerousExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".lnk", ".url", ".scf", ".reg", ".bat", ".cmd", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".hta",
            ".msi", ".msp"
        };

        public static PackageManifestV1 Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw Invalid("manifest JSON is required");
            if (json.IndexOf('\r') >= 0) throw Invalid("manifest JSON must not contain CR");
            // 与服务端一致：U+FFFD 意味着上游做过有损解码，清单内容已经被改写，
            // 继续解析等于在“被动过手”的清单上验签。
            if (json.IndexOf('\uFFFD') >= 0)
            {
                throw Invalid("manifest JSON must not contain U+FFFD replacement characters");
            }
            object raw;
            try
            {
                raw = Serializer.DeserializeObject(json);
            }
            catch (Exception)
            {
                throw Invalid("manifest JSON is malformed");
            }
            var root = ReleaseJson.AsMap(raw, "PACKAGE_MANIFEST_INVALID", "manifest");
            ReleaseJson.RequireExactKeys(root, ReleaseDtos.ManifestFieldNames, "PACKAGE_MANIFEST_INVALID", "manifest");
            var manifest = new PackageManifestV1
            {
                Schema = ReleaseJson.Text(root["schema"], "PACKAGE_MANIFEST_INVALID", "schema", 24, 24),
                ContractVersion = (int)ReleaseJson.Integer(root["contractVersion"], "PACKAGE_MANIFEST_INVALID", "contractVersion", 1, 1),
                ProductId = ReleaseJson.ProductId(root["productId"], "PACKAGE_MANIFEST_INVALID", "productId"),
                Version = ReleaseJson.Version(root["version"], "PACKAGE_MANIFEST_INVALID", "version"),
                InstallRoot = ReleaseJson.Text(root["installRoot"], "PACKAGE_MANIFEST_INVALID", "installRoot", 13, 13),
                DataRoot = ReleaseJson.Text(root["dataRoot"], "PACKAGE_MANIFEST_INVALID", "dataRoot", 14, 14),
                SignedAt = ReleaseJson.UtcSecond(root["signedAt"], "PACKAGE_MANIFEST_INVALID", "signedAt"),
                Algorithm = ReleaseJson.Text(root["algorithm"], "PACKAGE_MANIFEST_INVALID", "algorithm", 14, 14),
                KeyId = ReleaseJson.KeyId(root["keyId"], "PACKAGE_MANIFEST_INVALID", "keyId"),
                Signature = ReleaseJson.Base64Url(root["signature"], "PACKAGE_MANIFEST_INVALID", "signature", 40, 8192),
                Files = new List<PackageFileEntry>(),
                RequiredFiles = new List<string>()
            };
            if (manifest.Schema != ReleaseConstants.ManifestSchema) throw Invalid("unsupported manifest schema");
            if (manifest.InstallRoot != "program-files") throw Invalid("installRoot must be program-files");
            if (manifest.DataRoot != "local-app-data") throw Invalid("dataRoot must be local-app-data");
            if (manifest.Algorithm != ReleaseConstants.Algorithm) throw Invalid("algorithm must be RSA-PSS-SHA256");

            if (!(root["files"] is object[] rawFiles) || rawFiles.Length < 1 || rawFiles.Length > ReleaseConstants.MaxManifestFiles)
            {
                throw Invalid("files must be a non-empty array within limit");
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            long totalBytes = 0;
            foreach (var rawFile in rawFiles)
            {
                var map = ReleaseJson.AsMap(rawFile, "PACKAGE_MANIFEST_INVALID", "file");
                ReleaseJson.RequireExactKeys(map, ReleaseDtos.FileFieldNames, "PACKAGE_MANIFEST_INVALID", "file");
                var file = new PackageFileEntry
                {
                    Path = NormalizePath(map["path"], "file path"),
                    Size = ReleaseJson.Integer(map["size"], "PACKAGE_MANIFEST_INVALID", "file size", 0, ReleaseConstants.MaxPackageSize),
                    Sha256 = ReleaseJson.Sha256(map["sha256"], "PACKAGE_MANIFEST_INVALID", "file sha256")
                };
                if (!seen.Add(file.Path.ToLowerInvariant())) throw Invalid("duplicate file path under Windows semantics: " + file.Path);
                totalBytes += file.Size;
                if (totalBytes > 4L * 1024 * 1024 * 1024) throw Invalid("file sizes exceed the total budget");
                manifest.Files.Add(file);
            }
            manifest.Files = SortFiles(manifest.Files);

            if (!(root["requiredFiles"] is object[] rawRequired) || rawRequired.Length < 1 || rawRequired.Length > 64)
            {
                throw Invalid("requiredFiles must be a non-empty array within limit");
            }
            var fileSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in manifest.Files) fileSet.Add(file.Path);
            var requiredSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rawPath in rawRequired)
            {
                var required = NormalizePath(rawPath, "required file");
                if (!fileSet.Contains(required)) throw Invalid("required file is not listed: " + required);
                if (!requiredSeen.Add(required)) throw Invalid("duplicate required file: " + required);
                manifest.RequiredFiles.Add(required);
            }
            manifest.RequiredFiles = SortRequired(manifest.RequiredFiles);
            return manifest;
        }

        public static byte[] Canonicalize(PackageManifestV1 manifest)
        {
            if (manifest == null) throw Invalid("manifest is required");
            var sorted = SortFiles(manifest.Files);
            var requiredSorted = SortRequired(manifest.RequiredFiles);
            var lines = new List<string>
            {
                ReleaseConstants.ManifestHeader,
                "schema=" + manifest.Schema,
                "contractVersion=" + manifest.ContractVersion.ToString(CultureInfo.InvariantCulture),
                "productId=" + manifest.ProductId,
                "version=" + manifest.Version,
                "installRoot=" + manifest.InstallRoot,
                "dataRoot=" + manifest.DataRoot,
                "signedAt=" + manifest.SignedAt,
                "fileCount=" + sorted.Count.ToString(CultureInfo.InvariantCulture)
            };
            foreach (var file in sorted)
            {
                lines.Add("file=" + file.Path + "|" + file.Size.ToString(CultureInfo.InvariantCulture) + "|" + file.Sha256);
            }
            foreach (var required in requiredSorted)
            {
                lines.Add("required=" + required);
            }
            lines.Add("algorithm=" + manifest.Algorithm);
            lines.Add("keyId=" + manifest.KeyId);
            return Encoding.UTF8.GetBytes(string.Join("\n", lines) + "\n");
        }

        public static string Digest(PackageManifestV1 manifest)
        {
            return ReleaseJson.Sha256Hex(Canonicalize(manifest));
        }

        // 客户端安装前会按这份清单逐文件校验；这里先保证路径解析结果与服务端一致，
        // 防止出现“清单通过签名、但解压到清单之外”的路径穿越。
        public static string NormalizePath(object value, string label)
        {
            var text = ReleaseJson.Text(value, "PACKAGE_MANIFEST_INVALID", label, 1, 512);
            if (text.IndexOf('\\') >= 0) throw Invalid(label + " must use forward slashes");
            if (text.StartsWith("/", StringComparison.Ordinal) || Regex.IsMatch(text, @"^[A-Za-z]:", RegexOptions.CultureInvariant) || text.StartsWith("//", StringComparison.Ordinal))
            {
                throw Invalid(label + " must be relative");
            }
            if (text.EndsWith("/", StringComparison.Ordinal)) throw Invalid(label + " must not end with a slash");
            var segments = text.Split('/');
            foreach (var segment in segments)
            {
                if (segment.Length == 0 || segment == "." || segment == "..") throw Invalid(label + " contains an empty or traversal segment");
                if (segment.Length > 120) throw Invalid(label + " segment is too long");
                if (WindowsForbidden.IsMatch(segment)) throw Invalid(label + " contains a Windows-forbidden character");
                if (segment.EndsWith(".", StringComparison.Ordinal) || segment.EndsWith(" ", StringComparison.Ordinal))
                {
                    throw Invalid(label + " segment must not end with dot or space");
                }
                if (WindowsReserved.IsMatch(segment)) throw Invalid(label + " contains a Windows reserved device name");
            }
            var extension = System.IO.Path.GetExtension(text);
            var webUiScript = string.Equals(extension, ".js", StringComparison.OrdinalIgnoreCase) &&
                (text.StartsWith("App/WebUI/", StringComparison.OrdinalIgnoreCase) ||
                 text.StartsWith("WebUI/", StringComparison.OrdinalIgnoreCase));
            if (DangerousExtensions.Contains(extension) && !webUiScript) throw Invalid(label + " uses a dangerous extension");
            if (string.Equals(extension, ".ps1", StringComparison.OrdinalIgnoreCase))
            {
                var first = segments[0];
                if (!string.Equals(first, "installer", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(first, "tools", StringComparison.OrdinalIgnoreCase))
                {
                    throw Invalid(label + " only allows .ps1 under installer/ or tools/");
                }
            }
            return text;
        }

        private static IList<PackageFileEntry> SortFiles(IEnumerable<PackageFileEntry> files)
        {
            var result = new List<PackageFileEntry>(files ?? new List<PackageFileEntry>());
            result.Sort((left, right) =>
            {
                var a = left.Path.ToLowerInvariant();
                var b = right.Path.ToLowerInvariant();
                return string.CompareOrdinal(a, b);
            });
            return result;
        }

        private static IList<string> SortRequired(IEnumerable<string> requiredFiles)
        {
            var result = new List<string>(requiredFiles ?? new List<string>());
            result.Sort((left, right) => string.CompareOrdinal(left.ToLowerInvariant(), right.ToLowerInvariant()));
            return result;
        }

        private static ReleaseContractException Invalid(string message)
        {
            return new ReleaseContractException("PACKAGE_MANIFEST_INVALID", message);
        }
    }
}
