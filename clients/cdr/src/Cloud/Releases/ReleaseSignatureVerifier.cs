using System;
using System.Security.Cryptography;
using Moyu.Cdr.Licensing;

namespace Moyu.Cdr.Cloud.Releases
{
    // T4-07：跨端验签入口。先用发布公钥验证固定行 canonical 的 RSA-PSS-SHA256，
    // 再校验安装包哈希和包清单摘要；任何一步失败都必须由调用方 fail-closed。
    public static class ReleaseSignatureVerifier
    {
        public static bool VerifyMetadata(ReleaseMetadataV1 metadata, string publicKeyPem)
        {
            if (metadata == null) return false;
            try
            {
                using (var rsa = ReleasePublicKey.Load(publicKeyPem))
                {
                    var signature = ReleaseJson.DecodeBase64Url(
                        metadata.Signature,
                        "RELEASE_METADATA_INVALID",
                        "signature");
                    return rsa.VerifyData(
                        ReleaseMetadataCodec.Canonicalize(metadata),
                        signature,
                        HashAlgorithmName.SHA256,
                        RSASignaturePadding.Pss);
                }
            }
            catch (CryptographicException)
            {
                return false;
            }
            catch (ReleaseContractException)
            {
                return false;
            }
        }

        public static bool VerifyPackageManifest(PackageManifestV1 manifest, string publicKeyPem)
        {
            if (manifest == null) return false;
            try
            {
                using (var rsa = ReleasePublicKey.Load(publicKeyPem))
                {
                    var signature = ReleaseJson.DecodeBase64Url(
                        manifest.Signature,
                        "PACKAGE_MANIFEST_INVALID",
                        "signature");
                    return rsa.VerifyData(
                        PackageManifestCodec.Canonicalize(manifest),
                        signature,
                        HashAlgorithmName.SHA256,
                        RSASignaturePadding.Pss);
                }
            }
            catch (CryptographicException)
            {
                return false;
            }
            catch (ReleaseContractException)
            {
                return false;
            }
        }

        public static bool VerifyPackageBytes(ReleaseMetadataV1 metadata, byte[] packageBytes)
        {
            if (metadata == null || packageBytes == null) return false;
            return packageBytes.Length == metadata.PackageSize &&
                   ReleaseJson.Sha256Hex(packageBytes) == metadata.PackageSha256;
        }

        public static bool VerifyPackageManifestDigest(ReleaseMetadataV1 metadata, PackageManifestV1 manifest)
        {
            if (metadata == null || manifest == null) return false;
            return PackageManifestCodec.Digest(manifest) == metadata.PackageManifestSha256;
        }

        public static bool VerifyMetadataKeyBinding(ReleaseMetadataV1 metadata, PackageManifestV1 manifest)
        {
            if (metadata == null || manifest == null) return false;
            return metadata.ProductId == manifest.ProductId &&
                   metadata.Version == manifest.Version &&
                   metadata.PackageManifestKeyId == manifest.KeyId &&
                   VerifyPackageManifestDigest(metadata, manifest);
        }
    }

    public static class ReleasePublicKey
    {
        // net48 没有 RSA.ImportSubjectPublicKeyInfo；沿用同一程序集里已验证的
        // SPKI 解析器，统一支持 PEM 与 base64url DER。
        public static RSACng Load(string publicKeyPem)
        {
            if (string.IsNullOrWhiteSpace(publicKeyPem)) throw new CryptographicException("public key is empty");
            var parameters = RsaPem.ParseSubjectPublicKeyInfo(publicKeyPem.Trim());
            var rsa = new RSACng();
            try
            {
                rsa.ImportParameters(parameters);
                return rsa;
            }
            catch
            {
                rsa.Dispose();
                throw;
            }
        }
    }
}
