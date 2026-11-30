using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Releases
{
    // 服务端和 C# 共用同一套固定行协议。任何字段顺序、大小写或分隔符变化都会
    // 让签名验证失败；这正是防止“签名一份内容、执行另一份内容”的边界。
    public static class ReleaseMetadataCodec
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        public static ReleaseMetadataV1 Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw Invalid("metadata JSON is required");
            if (json.IndexOf('\r') >= 0) throw Invalid("metadata JSON must not contain CR");
            object raw;
            try
            {
                raw = Serializer.DeserializeObject(json);
            }
            catch (Exception)
            {
                throw Invalid("metadata JSON is malformed");
            }
            var root = ReleaseJson.AsMap(raw, "RELEASE_METADATA_INVALID", "metadata");
            ReleaseJson.RequireExactKeys(root, ReleaseDtos.MetadataFieldNames, "RELEASE_METADATA_INVALID", "metadata");
            var metadata = new ReleaseMetadataV1
            {
                Schema = ReleaseJson.Text(root["schema"], "RELEASE_METADATA_INVALID", "schema", 24, 24),
                ContractVersion = (int)ReleaseJson.Integer(root["contractVersion"], "RELEASE_METADATA_INVALID", "contractVersion", 1, 1),
                ProductId = ReleaseJson.ProductId(root["productId"], "RELEASE_METADATA_INVALID", "productId"),
                Channel = ReleaseJson.Text(root["channel"], "RELEASE_METADATA_INVALID", "channel", 4, 6),
                Version = ReleaseJson.Version(root["version"], "RELEASE_METADATA_INVALID", "version"),
                ReleaseSequence = ReleaseJson.Integer(root["releaseSequence"], "RELEASE_METADATA_INVALID", "releaseSequence", 1, 2147483647),
                PublishedAt = ReleaseJson.UtcSecond(root["publishedAt"], "RELEASE_METADATA_INVALID", "publishedAt"),
                ExpiresAt = ReleaseJson.UtcSecond(root["expiresAt"], "RELEASE_METADATA_INVALID", "expiresAt"),
                SignedAt = ReleaseJson.UtcSecond(root["signedAt"], "RELEASE_METADATA_INVALID", "signedAt"),
                MinHostVersion = ReleaseJson.Semver(root["minHostVersion"], "RELEASE_METADATA_INVALID", "minHostVersion"),
                MinBridgeVersion = ReleaseJson.Semver(root["minBridgeVersion"], "RELEASE_METADATA_INVALID", "minBridgeVersion"),
                MinClientVersion = ReleaseJson.Semver(root["minClientVersion"], "RELEASE_METADATA_INVALID", "minClientVersion"),
                PackageFormat = ReleaseJson.Text(root["packageFormat"], "RELEASE_METADATA_INVALID", "packageFormat", 3, 8),
                PackageFileName = ReleaseJson.FileName(root["packageFileName"], "RELEASE_METADATA_INVALID", "packageFileName"),
                PackageSize = ReleaseJson.Integer(root["packageSize"], "RELEASE_METADATA_INVALID", "packageSize", 1, ReleaseConstants.MaxPackageSize),
                PackageSha256 = ReleaseJson.Sha256(root["packageSha256"], "RELEASE_METADATA_INVALID", "packageSha256"),
                PackageDownloadPath = ReleaseJson.DownloadPath(root["packageDownloadPath"], "RELEASE_METADATA_INVALID", "packageDownloadPath"),
                PackageManifestSha256 = ReleaseJson.Sha256(root["packageManifestSha256"], "RELEASE_METADATA_INVALID", "packageManifestSha256"),
                PackageManifestKeyId = ReleaseJson.KeyId(root["packageManifestKeyId"], "RELEASE_METADATA_INVALID", "packageManifestKeyId"),
                Algorithm = ReleaseJson.Text(root["algorithm"], "RELEASE_METADATA_INVALID", "algorithm", 14, 14),
                KeyId = ReleaseJson.KeyId(root["keyId"], "RELEASE_METADATA_INVALID", "keyId"),
                Signature = ReleaseJson.Base64Url(root["signature"], "RELEASE_METADATA_INVALID", "signature", 40, 8192)
            };
            if (metadata.Schema != ReleaseConstants.MetadataSchema) throw Invalid("unsupported metadata schema");
            if (metadata.Channel != "stable" && metadata.Channel != "beta" && metadata.Channel != "trial") throw Invalid("channel must be stable|beta|trial");
            // T4-09/A：扁平分发交付 ZIP，元数据里 packageFormat 允许 nsis-exe|zip。
            if (metadata.PackageFormat != "nsis-exe" && metadata.PackageFormat != "zip")
            {
                throw Invalid("packageFormat must be nsis-exe|zip");
            }
            var expectedExtension = metadata.PackageFormat == "zip" ? ".zip" : ".exe";
            if (!metadata.PackageFileName.EndsWith(expectedExtension, StringComparison.OrdinalIgnoreCase))
            {
                throw Invalid("packageFileName must match packageFormat");
            }
            if (metadata.Algorithm != ReleaseConstants.Algorithm) throw Invalid("algorithm must be RSA-PSS-SHA256");
            if (string.CompareOrdinal(metadata.ExpiresAt, metadata.PublishedAt) <= 0)
            {
                throw Invalid("expiresAt must be later than publishedAt");
            }
            // 外链发布（网盘）时下载路径是 https 地址，不再要求内容寻址；
            // 服务端签名仍然覆盖这条 URL，客户端只按它打开浏览器。
            if (!metadata.PackageDownloadPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                var expectedDownloadPath = "/releases/artifacts/sha256/" + metadata.PackageSha256 + "/" + metadata.PackageFileName;
                if (metadata.PackageDownloadPath != expectedDownloadPath)
                {
                    throw Invalid("packageDownloadPath must match packageSha256 and packageFileName");
                }
            }
            return metadata;
        }

        public static byte[] Canonicalize(ReleaseMetadataV1 metadata)
        {
            if (metadata == null) throw Invalid("metadata is required");
            var lines = new[]
            {
                ReleaseConstants.MetadataHeader,
                "schema=" + metadata.Schema,
                "contractVersion=" + metadata.ContractVersion.ToString(CultureInfo.InvariantCulture),
                "productId=" + metadata.ProductId,
                "channel=" + metadata.Channel,
                "version=" + metadata.Version,
                "releaseSequence=" + metadata.ReleaseSequence.ToString(CultureInfo.InvariantCulture),
                "publishedAt=" + metadata.PublishedAt,
                "expiresAt=" + metadata.ExpiresAt,
                "signedAt=" + metadata.SignedAt,
                "minHostVersion=" + metadata.MinHostVersion,
                "minBridgeVersion=" + metadata.MinBridgeVersion,
                "minClientVersion=" + metadata.MinClientVersion,
                "packageFormat=" + metadata.PackageFormat,
                "packageFileName=" + metadata.PackageFileName,
                "packageSize=" + metadata.PackageSize.ToString(CultureInfo.InvariantCulture),
                "packageSha256=" + metadata.PackageSha256,
                "packageDownloadPath=" + metadata.PackageDownloadPath,
                "packageManifestSha256=" + metadata.PackageManifestSha256,
                "packageManifestKeyId=" + metadata.PackageManifestKeyId,
                "algorithm=" + metadata.Algorithm,
                "keyId=" + metadata.KeyId
            };
            return Encoding.UTF8.GetBytes(string.Join("\n", lines) + "\n");
        }

        private static ReleaseContractException Invalid(string message)
        {
            return new ReleaseContractException("RELEASE_METADATA_INVALID", message);
        }
    }
}
