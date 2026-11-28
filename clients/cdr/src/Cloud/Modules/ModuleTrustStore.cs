using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
    public enum ModuleVerificationPurpose
    {
        // 新安装/更新：签发密钥必须仍为 active，且当前时间和签名时间都在有效期内。
        NewInstall,
        // 已安装版本：按清单 signedAt 判断密钥有效期；retired 密钥仍可验证旧包，
        // revoked 一律拒绝，用于“密钥现在过期但旧包签名时有效”的离线启动。
        Installed
    }

    // T4-06：客户端信任锚只保存根公钥；keyring 由服务端下发，但必须先用本地
    // 根公钥验 rootSignature。私钥永远不进入客户端目录或进程环境。
    public sealed class ModuleTrustStore
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private readonly ModuleKeyring _keyring;
        public int Version { get { return _keyring.Version; } }
        public string RootKeyId { get { return _keyring.RootKeyId; } }

        private ModuleTrustStore(ModuleKeyring keyring)
        {
            _keyring = keyring;
        }

        public static ModuleTrustStore LoadFromProductionRoots(string keyringJson, DateTime now)
        {
            return LoadFromJson(keyringJson, ModuleRootTrust.LoadProductionRootsJson(), now);
        }

        // 生产代码只能通过内置/受保护根进入这里；显式 roots 仅供同程序集
        // 的 keyring 缓存复用，公开 API 不接收模块目录里的 root-keys.json。
        internal static ModuleTrustStore LoadFromJson(string keyringJson, string rootKeysJson, DateTime now)
        {
            var keyring = ModuleKeyringCodec.Parse(keyringJson);
            IDictionary<string, string> roots;
            try
            {
                roots = ParseRootKeys(rootKeysJson);
            }
            catch (Exception exception)
            {
                throw new ModuleTrustException("MODULE_ROOT_KEYS_INVALID", "root public keys are invalid: " + exception.Message);
            }
            if (!ModuleKeyringCodec.VerifyRootSignature(keyring, roots))
            {
                throw new ModuleTrustException("MODULE_KEYRING_SIGNATURE_INVALID", "keyring root signature is invalid");
            }
            return new ModuleTrustStore(keyring);
        }

        public ModuleManifestV1 Verify(ModuleManifestV1 manifest, byte[] packageBytes, DateTime now)
        {
            // 兼容既有调用：默认按“已安装版本”判断，保留按 signedAt 验证旧包的能力。
            return Verify(manifest, packageBytes, now, ModuleVerificationPurpose.Installed);
        }

        public ModuleManifestV1 Verify(
            ModuleManifestV1 manifest,
            byte[] packageBytes,
            DateTime now,
            ModuleVerificationPurpose purpose)
        {
            if (manifest == null) throw new ModuleTrustException("MODULE_MANIFEST_INVALID", "manifest is missing");
            if (manifest.Algorithm != ModuleConstants.Algorithm)
            {
                throw new ModuleTrustException("MODULE_MANIFEST_ALGORITHM_INVALID", "unsupported manifest algorithm");
            }
            var actualHash = ModuleHashes.Sha256Hex(packageBytes);
            if (!string.Equals(actualHash, manifest.PackageHash, StringComparison.Ordinal))
            {
                throw new ModuleTrustException("MODULE_ARTIFACT_HASH_MISMATCH", "artifact hash does not match manifest");
            }
            if (packageBytes.LongLength != manifest.PackageSize)
            {
                throw new ModuleTrustException("MODULE_ARTIFACT_SIZE_MISMATCH", "artifact size does not match manifest");
            }
            var signedAt = ParseUtc(manifest.SignedAt, "manifest.signedAt");
            var key = FindKeyForManifest(manifest.KeyId, signedAt, now, purpose);
            if (!ModuleSignatureVerifier.VerifyManifest(manifest, key.PublicKeySpki))
            {
                throw new ModuleTrustException("MODULE_MANIFEST_SIGNATURE_INVALID", "manifest signature is invalid");
            }
            return manifest;
        }

        public ModuleKey FindKey(string keyId, DateTime now)
        {
            var key = FindKeyById(keyId);
            if (string.Equals(key.Status, "revoked", StringComparison.Ordinal))
            {
                throw new ModuleTrustException("MODULE_SIGNING_KEY_REVOKED", "signing key is revoked");
            }
            if (ParseUtc(key.ValidFrom, "key.validFrom") > now ||
                ParseUtc(key.ValidTo, "key.validTo") <= now)
            {
                throw new ModuleTrustException("MODULE_SIGNING_KEY_UNAVAILABLE", "signing key is outside its validity window");
            }
            return key;
        }

        public string GetKeyStatus(string keyId)
        {
            return FindKeyById(keyId).Status;
        }

        private ModuleKey FindKeyForManifest(
            string keyId,
            DateTime signedAt,
            DateTime now,
            ModuleVerificationPurpose purpose)
        {
            var key = FindKeyById(keyId);
            if (string.Equals(key.Status, "revoked", StringComparison.Ordinal))
            {
                throw new ModuleTrustException("MODULE_SIGNING_KEY_REVOKED", "signing key is revoked");
            }

            var validFrom = ParseUtc(key.ValidFrom, "key.validFrom");
            var validTo = ParseUtc(key.ValidTo, "key.validTo");
            if (signedAt < validFrom || signedAt >= validTo)
            {
                // 旧包也可能在密钥有效窗口之外被签出；这里先拒绝，避免 retired
                // 密钥被当成“永远可用”的万能钥匙。
                throw new ModuleTrustException(
                    "MODULE_SIGNING_KEY_SIGNED_OUTSIDE_VALIDITY",
                    "manifest signedAt is outside the signing key validity window");
            }

            if (purpose == ModuleVerificationPurpose.NewInstall)
            {
                // 新安装/更新必须仍由 active 密钥签发，且下载当下密钥有效。
                if (!string.Equals(key.Status, "active", StringComparison.Ordinal))
                {
                    throw new ModuleTrustException(
                        "MODULE_SIGNING_KEY_NOT_ACTIVE",
                        "new install requires an active signing key");
                }
                if (now < validFrom || now >= validTo)
                {
                    throw new ModuleTrustException(
                        "MODULE_SIGNING_KEY_UNAVAILABLE",
                        "signing key is outside its validity window");
                }
            }
            else if (!string.Equals(key.Status, "active", StringComparison.Ordinal) &&
                     !string.Equals(key.Status, "retired", StringComparison.Ordinal) &&
                     !string.Equals(key.Status, "expired", StringComparison.Ordinal))
            {
                throw new ModuleTrustException(
                    "MODULE_SIGNING_KEY_UNAVAILABLE",
                    "signing key status is not usable for installed packages");
            }

            return key;
        }

        private ModuleKey FindKeyById(string keyId)
        {
            ModuleKey key = null;
            foreach (var candidate in _keyring.Keys)
            {
                if (string.Equals(candidate.KeyId, keyId, StringComparison.Ordinal))
                {
                    key = candidate;
                    break;
                }
            }
            if (key == null)
            {
                throw new ModuleTrustException("MODULE_SIGNING_KEY_UNAVAILABLE", "signing key is not in keyring");
            }
            return key;
        }

        private static DateTime ParseUtc(string text, string label)
        {
            if (string.IsNullOrWhiteSpace(text) ||
                !DateTime.TryParse(
                    text,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out var parsed))
            {
                throw new ModuleTrustException("MODULE_MANIFEST_INVALID", label + " must be a UTC date");
            }
            return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        }

        private static IDictionary<string, string> ParseRootKeys(string json)
        {
            var parsed = Serializer.DeserializeObject(json) as IDictionary<string, object>;
            if (parsed == null) throw new ModuleTrustException("MODULE_ROOT_KEYS_INVALID", "root keys must be a JSON object");
            var roots = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in parsed)
            {
                var value = pair.Value as string;
                if (string.IsNullOrWhiteSpace(value) || value.Length < 60 || value.IndexOf("PRIVATE KEY", StringComparison.Ordinal) >= 0)
                {
                    throw new ModuleTrustException("MODULE_ROOT_KEYS_INVALID", "root key " + pair.Key + " is invalid");
                }
                roots[pair.Key] = value;
            }
            return roots;
        }
    }

    public static class ModuleHashes
    {
        public static string Sha256Hex(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(bytes);
                var builder = new System.Text.StringBuilder(hash.Length * 2);
                foreach (var value in hash) builder.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                return builder.ToString();
            }
        }
    }
}
