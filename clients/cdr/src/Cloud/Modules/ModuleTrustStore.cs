using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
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

        public static ModuleTrustStore LoadFromJson(string keyringJson, string rootKeysJson, DateTime now)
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

        public static ModuleTrustStore LoadFromFiles(string keyringPath, string rootKeysPath, DateTime now)
        {
            if (string.IsNullOrWhiteSpace(keyringPath) || string.IsNullOrWhiteSpace(rootKeysPath))
            {
                throw new ModuleTrustException("MODULE_TRUST_NOT_CONFIGURED", "keyring and root key paths are required");
            }
            if (!File.Exists(keyringPath) || !File.Exists(rootKeysPath))
            {
                throw new ModuleTrustException("MODULE_TRUST_NOT_CONFIGURED", "keyring or root key file is missing");
            }
            var keyringJson = File.ReadAllText(keyringPath);
            var rootsJson = File.ReadAllText(rootKeysPath);
            if (keyringJson.IndexOf("PRIVATE KEY", StringComparison.Ordinal) >= 0 ||
                rootsJson.IndexOf("PRIVATE KEY", StringComparison.Ordinal) >= 0)
            {
                throw new ModuleTrustException("MODULE_TRUST_PRIVATE_MATERIAL", "client trust files must not contain private keys");
            }
            return LoadFromJson(keyringJson, rootsJson, now);
        }

        public ModuleManifestV1 Verify(ModuleManifestV1 manifest, byte[] packageBytes, DateTime now)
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
            var key = FindKey(manifest.KeyId, now);
            if (!ModuleSignatureVerifier.VerifyManifest(manifest, key.PublicKeySpki))
            {
                throw new ModuleTrustException("MODULE_MANIFEST_SIGNATURE_INVALID", "manifest signature is invalid");
            }
            return manifest;
        }

        public ModuleKey FindKey(string keyId, DateTime now)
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
            if (string.Equals(key.Status, "revoked", StringComparison.Ordinal))
            {
                throw new ModuleTrustException("MODULE_SIGNING_KEY_REVOKED", "signing key is revoked");
            }
            if (DateTime.Parse(key.ValidFrom, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) > now ||
                DateTime.Parse(key.ValidTo, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) <= now)
            {
                throw new ModuleTrustException("MODULE_SIGNING_KEY_UNAVAILABLE", "signing key is outside its validity window");
            }
            return key;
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
