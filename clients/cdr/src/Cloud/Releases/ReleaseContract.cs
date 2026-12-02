using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Moyu.Cdr.Cloud.Releases
{
    // T4-07：完整安装包更新供应链的客户端契约模型。
    // 签名只覆盖固定行协议；JSON 解析只负责取值，绝不能把原始 JSON 文本当签名输入。
    public static class ReleaseConstants
    {
        public const string MetadataSchema = "moyu.release.metadata.v1";
        public const string ManifestSchema = "moyu.package.manifest.v1";
        public const string Algorithm = "RSA-PSS-SHA256";
        public const int ContractVersion = 1;
        public const string MetadataHeader = "MOYU-RELEASE-METADATA-V1";
        public const string ManifestHeader = "MOYU-PACKAGE-MANIFEST-V1";
        public const long MaxPackageSize = 2000000000L;
        public const int MaxManifestFiles = 5000;
    }

    public sealed class ReleaseMetadataV1
    {
        public string Schema { get; set; }
        public int ContractVersion { get; set; }
        public string ProductId { get; set; }
        public string Channel { get; set; }
        public string Version { get; set; }
        public long ReleaseSequence { get; set; }
        public string PublishedAt { get; set; }
        public string ExpiresAt { get; set; }
        public string SignedAt { get; set; }
        public string MinHostVersion { get; set; }
        public string MinBridgeVersion { get; set; }
        public string MinClientVersion { get; set; }
        public string PackageFormat { get; set; }
        public string PackageFileName { get; set; }
        public long PackageSize { get; set; }
        public string PackageSha256 { get; set; }
        public string PackageDownloadPath { get; set; }
        public string PackageManifestSha256 { get; set; }
        public string PackageManifestKeyId { get; set; }
        public string Algorithm { get; set; }
        public string KeyId { get; set; }
        public string Signature { get; set; }
    }

    public sealed class PackageFileEntry
    {
        public string Path { get; set; }
        public long Size { get; set; }
        public string Sha256 { get; set; }
    }

    public sealed class PackageManifestV1
    {
        public string Schema { get; set; }
        public int ContractVersion { get; set; }
        public string ProductId { get; set; }
        public string Version { get; set; }
        public string InstallRoot { get; set; }
        public string DataRoot { get; set; }
        public string SignedAt { get; set; }
        public IList<PackageFileEntry> Files { get; set; }
        public IList<string> RequiredFiles { get; set; }
        public string Algorithm { get; set; }
        public string KeyId { get; set; }
        public string Signature { get; set; }
    }

    public sealed class ReleaseContractException : Exception
    {
        public ReleaseContractException(string code, string message) : base(message)
        {
            Code = code;
        }

        public string Code { get; private set; }
    }

    internal static class ReleaseJson
    {
        private static readonly Regex ProductIdPattern = new Regex(@"^[a-z][a-z0-9_-]{2,63}$", RegexOptions.CultureInvariant);
        private static readonly Regex VersionPattern = new Regex(@"^\d+\.\d+\.\d+$", RegexOptions.CultureInvariant);
        private static readonly Regex SemverPattern = new Regex(@"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$", RegexOptions.CultureInvariant);
        private static readonly Regex Sha256Pattern = new Regex(@"^[a-f0-9]{64}$", RegexOptions.CultureInvariant);
        private static readonly Regex KeyIdPattern = new Regex(@"^release-(test|prod)-[0-9]{4}-[0-9]{2}$", RegexOptions.CultureInvariant);
        private static readonly Regex Base64UrlPattern = new Regex(@"^[A-Za-z0-9_-]+$", RegexOptions.CultureInvariant);
        private static readonly Regex UtcSecondPattern = new Regex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$", RegexOptions.CultureInvariant);
        private static readonly Regex FileNamePattern = new Regex(@"^[A-Za-z0-9][A-Za-z0-9._-]{2,180}\.(exe|zip)$", RegexOptions.CultureInvariant);
        // 下载路径与制品文件名同口径：扁平分发只出 ZIP，但保留 .exe 兼容旧发布记录。
        private static readonly Regex DownloadPathPattern =
            new Regex(@"^/releases/artifacts/sha256/[a-f0-9]{64}/[A-Za-z0-9][A-Za-z0-9._-]{2,180}\.(exe|zip)$", RegexOptions.CultureInvariant);

        // T4-09/外链发布：网盘分享链接（https）。必须是 https，且主机名要命中白名单。
        private static readonly Regex DownloadPathOrExternalPattern =
            new Regex(@"^(/releases/artifacts/sha256/[a-f0-9]{64}/[A-Za-z0-9][A-Za-z0-9._-]{2,180}\.(exe|zip)|https://[A-Za-z0-9.-]+(/[^\s]*)?)$", RegexOptions.CultureInvariant);

        private static readonly string[] ExternalDownloadHosts =
        {
            "pan.baidu.com",
            "yun.baidu.com",
            "eyun.baidu.com"
        };
        private static readonly Regex ReasonPattern = new Regex(@"^[A-Za-z0-9._:-]{1,80}$", RegexOptions.CultureInvariant);

        public static void RequireExactKeys(IDictionary<string, object> map, string[] expected, string code, string label)
        {
            foreach (var key in map.Keys)
            {
                if (Array.IndexOf(expected, key) < 0)
                {
                    throw new ReleaseContractException(code, label + " contains unknown field " + key);
                }
            }
            foreach (var key in expected)
            {
                if (!map.ContainsKey(key))
                {
                    throw new ReleaseContractException(code, label + " is missing field " + key);
                }
            }
        }

        public static IDictionary<string, object> AsMap(object value, string code, string label)
        {
            if (!(value is IDictionary<string, object> map))
            {
                throw new ReleaseContractException(code, label + " must be an object");
            }
            return map;
        }

        public static string Text(object value, string code, string label, int min, int max)
        {
            if (!(value is string))
            {
                throw new ReleaseContractException(code, label + " must be a string");
            }
            var text = (string)value;
            if (text.Length < min || text.Length > max)
            {
                throw new ReleaseContractException(code, label + " length out of range");
            }
            if (text.IndexOf('\r') >= 0 || text.IndexOf('\n') >= 0 || text.IndexOf('\t') >= 0)
            {
                throw new ReleaseContractException(code, label + " must not contain CR/LF/tab");
            }
            if (text.Trim() != text)
            {
                throw new ReleaseContractException(code, label + " must not have outer spaces");
            }
            return text;
        }

        public static string Pattern(object value, string code, string label, Regex pattern, int min, int max)
        {
            var text = Text(value, code, label, min, max);
            if (!pattern.IsMatch(text))
            {
                throw new ReleaseContractException(code, label + " has invalid format");
            }
            return text;
        }

        public static string ProductId(object value, string code, string label)
        {
            return Pattern(value, code, label, ProductIdPattern, 3, 64);
        }

        public static string Version(object value, string code, string label)
        {
            return Pattern(value, code, label, VersionPattern, 5, 32);
        }

        public static string Semver(object value, string code, string label)
        {
            return Pattern(value, code, label, SemverPattern, 5, 64);
        }

        public static string Sha256(object value, string code, string label)
        {
            return Pattern(value, code, label, Sha256Pattern, 64, 64);
        }

        public static string KeyId(object value, string code, string label)
        {
            return Pattern(value, code, label, KeyIdPattern, 20, 20);
        }

        public static string FileName(object value, string code, string label)
        {
            return Pattern(value, code, label, FileNamePattern, 5, 184);
        }

        public static string Base64Url(object value, string code, string label, int min, int max)
        {
            return Pattern(value, code, label, Base64UrlPattern, min, max);
        }

        public static string UtcSecond(object value, string code, string label)
        {
            var text = Text(value, code, label, 20, 20);
            if (!UtcSecondPattern.IsMatch(text))
            {
                throw new ReleaseContractException(code, label + " must be UTC second");
            }
            try
            {
                DateTime.ParseExact(
                    text,
                    "yyyy-MM-dd'T'HH:mm:ss'Z'",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            }
            catch (FormatException)
            {
                throw new ReleaseContractException(code, label + " is invalid");
            }
            return text;
        }

        public static long Integer(object value, string code, string label, long minimum, long maximum)
        {
            long result;
            if (value is int)
            {
                result = (int)value;
            }
            else if (value is long)
            {
                result = (long)value;
            }
            else
            {
                throw new ReleaseContractException(code, label + " must be an integer");
            }
            if (result < minimum || result > maximum)
            {
                throw new ReleaseContractException(code, label + " out of range");
            }
            return result;
        }

        public static string DownloadPath(object value, string code, string label)
        {
            // T4-09/外链发布：包放在网盘时，下载路径就是一条 https 地址。
            // 必须与“内容寻址路径”二选一，并限定网盘域名，防止发布记录被改成钓鱼站。
            var text = Pattern(value, code, label, DownloadPathOrExternalPattern, 10, 380);
            if (!text.StartsWith("/", StringComparison.Ordinal))
            {
                Uri uri;
                if (!Uri.TryCreate(text, UriKind.Absolute, out uri) ||
                    !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ReleaseContractException(code, label + " must be an https url");
                }

                var host = uri.Host.ToLowerInvariant();
                var allowed = false;
                foreach (var domain in ExternalDownloadHosts)
                {
                    if (host == domain || host.EndsWith("." + domain, StringComparison.Ordinal))
                    {
                        allowed = true;
                        break;
                    }
                }

                if (!allowed)
                {
                    throw new ReleaseContractException(code, label + " host is not allowlisted");
                }
            }

            return text;
        }

        public static string Reason(object value, string code, string label)
        {
            return Pattern(value, code, label, ReasonPattern, 1, 80);
        }

        public static byte[] DecodeBase64Url(string value, string code, string label)
        {
            if (string.IsNullOrWhiteSpace(value) || value.IndexOf('=') >= 0 || value.IndexOf('+') >= 0 || value.IndexOf('/') >= 0)
            {
                throw new ReleaseContractException(code, label + " must be base64url without padding");
            }
            try
            {
                var padded = value.Replace('-', '+').Replace('_', '/');
                switch (padded.Length % 4)
                {
                    case 2: padded += "=="; break;
                    case 3: padded += "="; break;
                    case 1: throw new ReleaseContractException(code, label + " has invalid base64url length");
                }
                return Convert.FromBase64String(padded);
            }
            catch (FormatException)
            {
                throw new ReleaseContractException(code, label + " is not valid base64url");
            }
        }

        public static string Sha256Hex(byte[] value)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var builder = new StringBuilder(64);
                foreach (var item in sha.ComputeHash(value))
                {
                    builder.Append(item.ToString("x2", CultureInfo.InvariantCulture));
                }
                return builder.ToString();
            }
        }

        public static bool OrdinalLess(string left, string right)
        {
            return string.CompareOrdinal(left, right) < 0;
        }
    }

    internal static class ReleaseDtos
    {
        private static readonly string[] MetadataKeys =
        {
            "schema", "contractVersion", "productId", "channel", "version", "releaseSequence",
            "publishedAt", "expiresAt", "signedAt", "minHostVersion", "minBridgeVersion",
            "minClientVersion", "packageFormat", "packageFileName", "packageSize", "packageSha256",
            "packageDownloadPath", "packageManifestSha256", "packageManifestKeyId", "algorithm",
            "keyId", "signature"
        };

        private static readonly string[] ManifestKeys =
        {
            "schema", "contractVersion", "productId", "version", "installRoot", "dataRoot",
            "signedAt", "files", "requiredFiles", "algorithm", "keyId", "signature"
        };

        private static readonly string[] FileKeys = { "path", "size", "sha256" };

        public static string[] MetadataFieldNames { get { return MetadataKeys; } }
        public static string[] ManifestFieldNames { get { return ManifestKeys; } }
        public static string[] FileFieldNames { get { return FileKeys; } }
    }
}
