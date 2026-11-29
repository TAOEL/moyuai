using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Moyu.Cdr.Cloud.Modules;

namespace Moyu.Cdr.Cloud.Releases
{
    public enum AuthenticodePolicy
    {
        Required,
        AllowUnsignedForTrialTestBuild
    }

    public sealed class ReleaseIntegrityResult
    {
        public string PackagePath { get; set; }
        public long PackageSize { get; set; }
        public string PackageSha256 { get; set; }
        public PackageManifestV1 Manifest { get; set; }
        public AuthenticodeCheck Authenticode { get; set; }
    }

    // T4-08 卡 2：下载完成后、进入第二确认前，必须一次性验证：
    // 文件大小/SHA-256、包清单签名与 digest、清单与元数据绑定、Authenticode。
    // 任何失败都不得把文件交给安装启动器。
    public sealed class ReleaseIntegrityVerifier
    {
        private readonly ReleaseTrustStore _trustStore;
        private readonly IAuthenticodeVerifier _authenticode;

        public ReleaseIntegrityVerifier(
            ReleaseTrustStore trustStore,
            IAuthenticodeVerifier authenticode)
        {
            if (trustStore == null) throw new ArgumentNullException("trustStore");
            if (authenticode == null) throw new ArgumentNullException("authenticode");
            _trustStore = trustStore;
            _authenticode = authenticode;
        }

        public ReleaseIntegrityResult VerifyPackage(
            ReleaseMetadataV1 metadata,
            ReleaseKeyring keyring,
            string packagePath,
            string manifestJson,
            bool requireManifest,
            AuthenticodePolicy authenticodePolicy,
            IList<string> allowedSignerThumbprints)
        {
            if (metadata == null) throw new ArgumentNullException("metadata");
            if (keyring == null) throw new ArgumentNullException("keyring");
            if (string.IsNullOrWhiteSpace(packagePath) || !File.Exists(packagePath))
            {
                throw new ReleaseContractException(
                    "RELEASE_PACKAGE_MISSING",
                    "verified package file is missing");
            }
            var fullPath = Path.GetFullPath(packagePath);
            var size = new FileInfo(fullPath).Length;
            if (size != metadata.PackageSize)
            {
                throw new ReleaseContractException(
                    "RELEASE_PACKAGE_SIZE_INVALID",
                    "package size does not match release metadata");
            }
            var hash = Sha256File(fullPath);
            if (!string.Equals(hash, metadata.PackageSha256, StringComparison.Ordinal))
            {
                throw new ReleaseContractException(
                    "RELEASE_PACKAGE_HASH_INVALID",
                    "package SHA-256 does not match release metadata");
            }

            PackageManifestV1 manifest = null;
            if (!string.IsNullOrWhiteSpace(manifestJson))
            {
                manifest = PackageManifestCodec.Parse(manifestJson);
                var keyPem = _trustStore.ManifestKeyPem(keyring, manifest);
                if (keyPem == null)
                {
                    throw new ReleaseContractException(
                        "RELEASE_MANIFEST_KEY_UNAVAILABLE",
                        "package manifest key is missing, revoked, wrong purpose or outside its validity");
                }
                if (!ReleaseSignatureVerifier.VerifyPackageManifest(manifest, keyPem))
                {
                    throw new ReleaseContractException(
                        "RELEASE_MANIFEST_SIGNATURE_INVALID",
                        "package manifest signature is invalid");
                }
                if (!ReleaseSignatureVerifier.VerifyPackageManifestDigest(metadata, manifest))
                {
                    throw new ReleaseContractException(
                        "RELEASE_MANIFEST_DIGEST_INVALID",
                        "package manifest digest does not match release metadata");
                }
                if (!ReleaseSignatureVerifier.VerifyMetadataKeyBinding(metadata, manifest))
                {
                    throw new ReleaseContractException(
                        "RELEASE_MANIFEST_BINDING_INVALID",
                        "package manifest is not bound to release metadata");
                }
                if (ModuleVersionComparer.Compare(manifest.Version, metadata.Version) != 0)
                {
                    throw new ReleaseContractException(
                        "RELEASE_MANIFEST_VERSION_MISMATCH",
                        "package manifest version does not match release metadata");
                }
            }
            else if (requireManifest)
            {
                throw new ReleaseContractException(
                    "RELEASE_MANIFEST_REQUIRED",
                    "stable/beta package must include a signed package manifest");
            }

            var authenticode = _authenticode.Verify(fullPath);
            if (authenticodePolicy == AuthenticodePolicy.Required)
            {
                if (!authenticode.IsValid)
                {
                    throw new ReleaseContractException(
                        "RELEASE_AUTHENTICODE_INVALID",
                        "installer Authenticode is not valid: " +
                        (authenticode.ErrorCode ?? "unknown") + " " +
                        (authenticode.ErrorMessage ?? string.Empty));
                }
                if (!IsAllowedSigner(authenticode.SignerThumbprint, allowedSignerThumbprints))
                {
                    throw new ReleaseContractException(
                        "RELEASE_AUTHENTICODE_SIGNER_NOT_ALLOWED",
                        "installer signer is not in the allowed thumbprint list");
                }
            }
            else if (authenticodePolicy == AuthenticodePolicy.AllowUnsignedForTrialTestBuild)
            {
                if (!authenticode.IsValid && authenticode.ErrorCode != "UNSIGNED")
                {
                    throw new ReleaseContractException(
                        "RELEASE_AUTHENTICODE_INVALID",
                        "trial installer signature is present but invalid: " +
                        (authenticode.ErrorCode ?? "unknown"));
                }
            }
            else
            {
                throw new ReleaseContractException(
                    "RELEASE_AUTHENTICODE_POLICY_INVALID",
                    "unknown Authenticode policy");
            }

            return new ReleaseIntegrityResult
            {
                PackagePath = fullPath,
                PackageSize = size,
                PackageSha256 = hash,
                Manifest = manifest,
                Authenticode = authenticode
            };
        }

        // 安装器解包后由卡 5 的包加载门禁调用：逐文件比对清单里的 size/SHA-256，
        // 不允许把“清单签名通过”当成“目录内容真的没被改过”。
        public static void VerifyPackageDirectory(PackageManifestV1 manifest, string packageRoot)
        {
            if (manifest == null) throw new ArgumentNullException("manifest");
            if (string.IsNullOrWhiteSpace(packageRoot) || !Directory.Exists(packageRoot))
            {
                throw new ReleaseContractException(
                    "RELEASE_PACKAGE_DIRECTORY_MISSING",
                    "package directory is missing");
            }
            var root = Path.GetFullPath(packageRoot).TrimEnd(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (var file in manifest.Files)
            {
                var relative = file.Path.Replace('/', Path.DirectorySeparatorChar);
                var full = Path.GetFullPath(Path.Combine(root, relative));
                if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ReleaseContractException(
                        "RELEASE_PACKAGE_PATH_ESCAPE",
                        "manifest file escapes package root: " + file.Path);
                }
                if (!File.Exists(full))
                {
                    throw new ReleaseContractException(
                        "RELEASE_PACKAGE_FILE_MISSING",
                        "manifest file is missing: " + file.Path);
                }
                var actualSize = new FileInfo(full).Length;
                if (actualSize != file.Size)
                {
                    throw new ReleaseContractException(
                        "RELEASE_PACKAGE_FILE_SIZE_INVALID",
                        "manifest file size mismatch: " + file.Path);
                }
                if (!string.Equals(Sha256File(full), file.Sha256, StringComparison.Ordinal))
                {
                    throw new ReleaseContractException(
                        "RELEASE_PACKAGE_FILE_HASH_INVALID",
                        "manifest file hash mismatch: " + file.Path);
                }
            }
        }

        private static bool IsAllowedSigner(string thumbprint, IList<string> allowed)
        {
            if (string.IsNullOrWhiteSpace(thumbprint) || allowed == null || allowed.Count == 0)
            {
                return false;
            }
            var normalized = NormalizeThumbprint(thumbprint);
            foreach (var candidate in allowed)
            {
                if (string.Equals(normalized, NormalizeThumbprint(candidate), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string NormalizeThumbprint(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            return value.Replace(" ", string.Empty)
                .Replace(":", string.Empty)
                .Replace("-", string.Empty)
                .Trim()
                .ToLowerInvariant();
        }

        private static string Sha256File(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var hash = sha.ComputeHash(stream);
                var builder = new StringBuilder(hash.Length * 2);
                foreach (var value in hash)
                {
                    builder.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                }
                return builder.ToString();
            }
        }
    }
}
