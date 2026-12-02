using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Releases
{
    // T4-08：客户端不能直接相信 /releases/keyring 的普通 JSON。
    // keyring 必须先由编译进程序的更新根公钥验签，再从其中选出
    // purpose=release-metadata 的 key 验证发布元数据。
    public static class ReleaseTrustConstants
    {
        public const string KeyringSchema = "moyu.release.keyring.v1";
        public const string RootTrustSchema = "moyu.release.root-trust.v1";
        public const string Algorithm = "RSA-PSS-SHA256";
        public const string MetadataPurpose = "release-metadata";
        public const string ManifestPurpose = "package-manifest";
    }

    public sealed class ReleaseRootKey
    {
        public string RootKeyId { get; set; }
        public string Algorithm { get; set; }
        public string PublicKeySpki { get; set; }
        public string Fingerprint { get; set; }
        public string Purpose { get; set; }
        public string Status { get; set; }
        public string ValidFrom { get; set; }
        public string ValidTo { get; set; }
        public string RevokedAt { get; set; }
        public string RevokedReason { get; set; }
    }

    public sealed class ReleaseRootTrust
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        public string Schema { get; set; }
        public string Environment { get; set; }
        public IList<ReleaseRootKey> Roots { get; set; }

        public ReleaseRootTrust()
        {
            Schema = ReleaseTrustConstants.RootTrustSchema;
            Environment = "prod";
            Roots = new List<ReleaseRootKey>();
        }

        public static ReleaseRootTrust LoadDefault()
        {
            // 生产根必须编译进程序集，不能从安装目录、环境变量或网络读取。
            // 根为空时更新检查必须 fail-closed，而不是退化成“不校验”。
            var assembly = typeof(ReleaseRootTrust).Assembly;
            using (var stream = assembly.GetManifestResourceStream(
                "Moyu.Cdr.Cloud.Trust.release-root-keys.json"))
            {
                if (stream == null)
                {
                    return new ReleaseRootTrust();
                }
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return Parse(reader.ReadToEnd());
                }
            }
        }

        public static ReleaseRootTrust Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ReleaseContractException("RELEASE_ROOT_TRUST_INVALID", "root trust JSON is required");
            }
            object raw;
            try
            {
                raw = Serializer.DeserializeObject(json);
            }
            catch (Exception)
            {
                throw new ReleaseContractException("RELEASE_ROOT_TRUST_INVALID", "root trust JSON is malformed");
            }
            var root = ReleaseJson.AsMap(raw, "RELEASE_ROOT_TRUST_INVALID", "root trust");
            ReleaseJson.RequireExactKeys(
                root,
                new[] { "schema", "environment", "roots" },
                "RELEASE_ROOT_TRUST_INVALID",
                "root trust");
            var schema = ReleaseJson.Text(root["schema"], "RELEASE_ROOT_TRUST_INVALID", "schema", 26, 26);
            if (schema != ReleaseTrustConstants.RootTrustSchema)
            {
                throw new ReleaseContractException("RELEASE_ROOT_TRUST_INVALID", "unsupported root trust schema");
            }
            var environment = ReleaseJson.Text(root["environment"], "RELEASE_ROOT_TRUST_INVALID", "environment", 4, 4);
            if (environment != "test" && environment != "prod")
            {
                throw new ReleaseContractException("RELEASE_ROOT_TRUST_INVALID", "environment must be test|prod");
            }
            var array = root["roots"];
            if (array == null)
            {
                throw new ReleaseContractException("RELEASE_ROOT_TRUST_INVALID", "roots is required");
            }
            var roots = new List<ReleaseRootKey>();
            foreach (var item in (object[])array)
            {
                var map = ReleaseJson.AsMap(item, "RELEASE_ROOT_TRUST_INVALID", "root key");
                ReleaseJson.RequireExactKeys(
                    map,
                    new[]
                    {
                        "rootKeyId", "algorithm", "publicKeySpki", "fingerprint", "purpose",
                        "status", "validFrom", "validTo", "revokedAt", "revokedReason"
                    },
                    "RELEASE_ROOT_TRUST_INVALID",
                    "root key");
                var rootKeyId = ReleaseJson.Pattern(
                    map["rootKeyId"],
                    "RELEASE_ROOT_TRUST_INVALID",
                    "rootKeyId",
                    new System.Text.RegularExpressions.Regex(@"^root-(test|prod)-[0-9]{4}$"),
                    14,
                    14);
                if (!rootKeyId.Contains("-" + environment + "-"))
                {
                    throw new ReleaseContractException(
                        "RELEASE_ROOT_TRUST_INVALID",
                        "rootKeyId environment does not match root trust environment");
                }
                var algorithm = ReleaseJson.Text(
                    map["algorithm"], "RELEASE_ROOT_TRUST_INVALID", "algorithm", 14, 14);
                if (algorithm != ReleaseTrustConstants.Algorithm)
                {
                    throw new ReleaseContractException("RELEASE_ROOT_TRUST_INVALID", "algorithm mismatch");
                }
                var spki = ReleaseJson.Base64Url(
                    map["publicKeySpki"], "RELEASE_ROOT_TRUST_INVALID", "publicKeySpki", 100, 2048);
                var fingerprint = ReleaseJson.Base64Url(
                    map["fingerprint"], "RELEASE_ROOT_TRUST_INVALID", "fingerprint", 43, 43);
                var purpose = ReleaseJson.Text(
                    map["purpose"], "RELEASE_ROOT_TRUST_INVALID", "purpose", 15, 24);
                if (purpose != "release-keyring" && purpose != "release-keyring-recovery")
                {
                    throw new ReleaseContractException("RELEASE_ROOT_TRUST_INVALID", "root purpose mismatch");
                }
                var status = ReleaseJson.Text(
                    map["status"], "RELEASE_ROOT_TRUST_INVALID", "status", 6, 8);
                if (status != "active" && status != "retired" && status != "revoked")
                {
                    throw new ReleaseContractException("RELEASE_ROOT_TRUST_INVALID", "root status mismatch");
                }
                var validFrom = ReleaseJson.UtcSecond(
                    map["validFrom"], "RELEASE_ROOT_TRUST_INVALID", "validFrom");
                var validTo = ReleaseJson.UtcSecond(
                    map["validTo"], "RELEASE_ROOT_TRUST_INVALID", "validTo");
                var revokedAt = map["revokedAt"] == null
                    ? null
                    : ReleaseJson.UtcSecond(map["revokedAt"], "RELEASE_ROOT_TRUST_INVALID", "revokedAt");
                var revokedReason = map["revokedReason"] == null
                    ? null
                    : ReleaseJson.Text(
                        map["revokedReason"], "RELEASE_ROOT_TRUST_INVALID", "revokedReason", 1, 80);
                roots.Add(new ReleaseRootKey
                {
                    RootKeyId = rootKeyId,
                    Algorithm = algorithm,
                    PublicKeySpki = spki,
                    Fingerprint = fingerprint,
                    Purpose = purpose,
                    Status = status,
                    ValidFrom = validFrom,
                    ValidTo = validTo,
                    RevokedAt = revokedAt,
                    RevokedReason = revokedReason
                });
            }
            return new ReleaseRootTrust
            {
                Schema = schema,
                Environment = environment,
                Roots = roots
            };
        }

        public ReleaseRootKey Find(string rootKeyId)
        {
            if (Roots == null) return null;
            foreach (var root in Roots)
            {
                if (string.Equals(root.RootKeyId, rootKeyId, StringComparison.Ordinal))
                {
                    return root;
                }
            }
            return null;
        }
    }

    public sealed class ReleaseKeyringKey
    {
        public string KeyId { get; set; }
        public string Algorithm { get; set; }
        public string PublicKeySpki { get; set; }
        public string Fingerprint { get; set; }
        public string Purpose { get; set; }
        public string Status { get; set; }
        public string ValidFrom { get; set; }
        public string ValidTo { get; set; }
        public string RevokedAt { get; set; }
        public string RevokedReason { get; set; }
    }

    public sealed class ReleaseKeyring
    {
        public string Schema { get; set; }
        public int Version { get; set; }
        public string Environment { get; set; }
        public string GeneratedAt { get; set; }
        public string RootKeyId { get; set; }
        public IList<ReleaseKeyringKey> Keys { get; set; }
        public string RootSignatureKeyId { get; set; }
        public string RootSignatureAlgorithm { get; set; }
        public string RootSignatureValue { get; set; }
    }

    public static class ReleaseKeyringCodec
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        public static ReleaseKeyring Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ReleaseContractException("RELEASE_KEYRING_INVALID", "keyring JSON is required");
            }
            object raw;
            try
            {
                raw = Serializer.DeserializeObject(json);
            }
            catch (Exception)
            {
                throw new ReleaseContractException("RELEASE_KEYRING_INVALID", "keyring JSON is malformed");
            }
            var root = ReleaseJson.AsMap(raw, "RELEASE_KEYRING_INVALID", "keyring");
            ReleaseJson.RequireExactKeys(
                root,
                new[] { "schema", "version", "environment", "generatedAt", "rootKeyId", "keys", "rootSignature" },
                "RELEASE_KEYRING_INVALID",
                "keyring");
            var schema = ReleaseJson.Text(root["schema"], "RELEASE_KEYRING_INVALID", "schema", 23, 23);
            if (schema != ReleaseTrustConstants.KeyringSchema)
            {
                throw new ReleaseContractException("RELEASE_KEYRING_INVALID", "unsupported keyring schema");
            }
            var version = (int)ReleaseJson.Integer(
                root["version"], "RELEASE_KEYRING_INVALID", "version", 1, int.MaxValue);
            var environment = ReleaseJson.Text(
                root["environment"], "RELEASE_KEYRING_INVALID", "environment", 4, 4);
            if (environment != "test" && environment != "prod")
            {
                throw new ReleaseContractException("RELEASE_KEYRING_INVALID", "environment must be test|prod");
            }
            var generatedAt = ReleaseJson.UtcSecond(
                root["generatedAt"], "RELEASE_KEYRING_INVALID", "generatedAt");
            var rootKeyId = ReleaseJson.Pattern(
                root["rootKeyId"],
                "RELEASE_KEYRING_INVALID",
                "rootKeyId",
                new System.Text.RegularExpressions.Regex(@"^root-(test|prod)-[0-9]{4}$"),
                14,
                14);
            var array = root["keys"];
            if (array == null)
            {
                throw new ReleaseContractException("RELEASE_KEYRING_INVALID", "keys is required");
            }
            var keys = new List<ReleaseKeyringKey>();
            foreach (var item in (object[])array)
            {
                var map = ReleaseJson.AsMap(item, "RELEASE_KEYRING_INVALID", "keyring key");
                ReleaseJson.RequireExactKeys(
                    map,
                    new[]
                    {
                        "keyId", "algorithm", "publicKeySpki", "fingerprint", "purpose",
                        "status", "validFrom", "validTo", "revokedAt", "revokedReason"
                    },
                    "RELEASE_KEYRING_INVALID",
                    "keyring key");
                var keyId = ReleaseJson.Pattern(
                    map["keyId"],
                    "RELEASE_KEYRING_INVALID",
                    "keyId",
                    new System.Text.RegularExpressions.Regex(@"^release-(test|prod)-[0-9]{4}-[0-9]{2}$"),
                    20,
                    20);
                var algorithm = ReleaseJson.Text(
                    map["algorithm"], "RELEASE_KEYRING_INVALID", "algorithm", 14, 14);
                if (algorithm != ReleaseTrustConstants.Algorithm)
                {
                    throw new ReleaseContractException("RELEASE_KEYRING_INVALID", "key algorithm mismatch");
                }
                var purpose = ReleaseJson.Text(
                    map["purpose"], "RELEASE_KEYRING_INVALID", "purpose", 14, 21);
                if (purpose != ReleaseTrustConstants.MetadataPurpose &&
                    purpose != ReleaseTrustConstants.ManifestPurpose &&
                    purpose != "authenticode-evidence")
                {
                    throw new ReleaseContractException("RELEASE_KEYRING_INVALID", "key purpose mismatch");
                }
                var status = ReleaseJson.Text(
                    map["status"], "RELEASE_KEYRING_INVALID", "status", 6, 8);
                if (status != "active" && status != "retired" && status != "revoked")
                {
                    throw new ReleaseContractException("RELEASE_KEYRING_INVALID", "key status mismatch");
                }
                keys.Add(new ReleaseKeyringKey
                {
                    KeyId = keyId,
                    Algorithm = algorithm,
                    PublicKeySpki = ReleaseJson.Base64Url(
                        map["publicKeySpki"], "RELEASE_KEYRING_INVALID", "publicKeySpki", 100, 2048),
                    Fingerprint = ReleaseJson.Base64Url(
                        map["fingerprint"], "RELEASE_KEYRING_INVALID", "fingerprint", 43, 43),
                    Purpose = purpose,
                    Status = status,
                    ValidFrom = ReleaseJson.UtcSecond(
                        map["validFrom"], "RELEASE_KEYRING_INVALID", "validFrom"),
                    ValidTo = ReleaseJson.UtcSecond(
                        map["validTo"], "RELEASE_KEYRING_INVALID", "validTo"),
                    RevokedAt = map["revokedAt"] == null
                        ? null
                        : ReleaseJson.UtcSecond(
                            map["revokedAt"], "RELEASE_KEYRING_INVALID", "revokedAt"),
                    RevokedReason = map["revokedReason"] == null
                        ? null
                        : ReleaseJson.Text(
                            map["revokedReason"], "RELEASE_KEYRING_INVALID", "revokedReason", 1, 80)
                });
            }
            var signature = ReleaseJson.AsMap(
                root["rootSignature"], "RELEASE_KEYRING_INVALID", "rootSignature");
            ReleaseJson.RequireExactKeys(
                signature,
                new[] { "keyId", "algorithm", "value" },
                "RELEASE_KEYRING_INVALID",
                "rootSignature");
            var signatureKeyId = ReleaseJson.Pattern(
                signature["keyId"],
                "RELEASE_KEYRING_INVALID",
                "rootSignature.keyId",
                new System.Text.RegularExpressions.Regex(@"^root-(test|prod)-[0-9]{4}$"),
                14,
                14);
            if (signatureKeyId != rootKeyId)
            {
                throw new ReleaseContractException(
                    "RELEASE_KEYRING_INVALID",
                    "rootSignature.keyId must equal rootKeyId");
            }
            var signatureAlgorithm = ReleaseJson.Text(
                signature["algorithm"], "RELEASE_KEYRING_INVALID", "rootSignature.algorithm", 14, 14);
            if (signatureAlgorithm != ReleaseTrustConstants.Algorithm)
            {
                throw new ReleaseContractException("RELEASE_KEYRING_INVALID", "root signature algorithm mismatch");
            }
            return new ReleaseKeyring
            {
                Schema = schema,
                Version = version,
                Environment = environment,
                GeneratedAt = generatedAt,
                RootKeyId = rootKeyId,
                Keys = keys,
                RootSignatureKeyId = signatureKeyId,
                RootSignatureAlgorithm = signatureAlgorithm,
                RootSignatureValue = ReleaseJson.Base64Url(
                    signature["value"], "RELEASE_KEYRING_INVALID", "rootSignature.value", 40, 8192)
            };
        }

        public static byte[] Canonicalize(ReleaseKeyring keyring)
        {
            if (keyring == null)
            {
                throw new ReleaseContractException("RELEASE_KEYRING_INVALID", "keyring is required");
            }
            var sorted = new List<ReleaseKeyringKey>(keyring.Keys);
            sorted.Sort((left, right) => string.CompareOrdinal(left.KeyId, right.KeyId));
            var lines = new List<string>
            {
                "MOYU-RELEASE-KEYRING-V1",
                "schema=" + keyring.Schema,
                "version=" + keyring.Version.ToString(CultureInfo.InvariantCulture),
                "environment=" + keyring.Environment,
                "generatedAt=" + keyring.GeneratedAt,
                "rootKeyId=" + keyring.RootKeyId
            };
            foreach (var key in sorted)
            {
                lines.Add("key=" + string.Join("|", new[]
                {
                    key.KeyId,
                    key.Algorithm,
                    key.PublicKeySpki,
                    key.Fingerprint,
                    key.Purpose,
                    key.Status,
                    key.ValidFrom,
                    key.ValidTo,
                    key.RevokedAt ?? "-",
                    key.RevokedReason ?? "-"
                }));
            }
            return Encoding.UTF8.GetBytes(string.Join("\n", lines) + "\n");
        }

        public static bool VerifyRootSignature(ReleaseKeyring keyring, ReleaseRootTrust rootTrust)
        {
            if (keyring == null || rootTrust == null || rootTrust.Roots == null) return false;
            var root = rootTrust.Find(keyring.RootKeyId);
            if (root == null) return false;
            if (root.Status == "revoked") return false;
            if (root.Purpose != "release-keyring" && root.Purpose != "release-keyring-recovery") return false;
            var generatedAt = DateTime.Parse(
                keyring.GeneratedAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            if (DateTime.Parse(root.ValidFrom, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal) > generatedAt ||
                DateTime.Parse(root.ValidTo, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal) <= generatedAt)
            {
                return false;
            }
            try
            {
                using (var rsa = ReleasePublicKey.Load(SpkiToPem(root.PublicKeySpki)))
                {
                    return rsa.VerifyData(
                        Canonicalize(keyring),
                        ReleaseJson.DecodeBase64Url(
                            keyring.RootSignatureValue,
                            "RELEASE_KEYRING_INVALID",
                            "rootSignature.value"),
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

        public static string SpkiToPem(string spkiBase64Url)
        {
            var der = ReleaseJson.DecodeBase64Url(
                spkiBase64Url,
                "RELEASE_KEYRING_INVALID",
                "publicKeySpki");
            return "-----BEGIN PUBLIC KEY-----\n" +
                   Convert.ToBase64String(der, Base64FormattingOptions.InsertLineBreaks) +
                   "\n-----END PUBLIC KEY-----\n";
        }
    }

    public sealed class ReleaseTrustStore
    {
        private readonly ReleaseRootTrust _rootTrust;

        public ReleaseTrustStore(ReleaseRootTrust rootTrust)
        {
            if (rootTrust == null) throw new ArgumentNullException("rootTrust");
            _rootTrust = rootTrust;
        }

        public ReleaseRootTrust RootTrust
        {
            get { return _rootTrust; }
        }

        public ReleaseKeyring LoadAndVerify(string keyringJson)
        {
            if (_rootTrust.Roots == null || _rootTrust.Roots.Count == 0)
            {
                throw new ReleaseContractException(
                    "RELEASE_ROOT_TRUST_UNAVAILABLE",
                    "release root trust is not configured");
            }
            var keyring = ReleaseKeyringCodec.Parse(keyringJson);
            if (keyring.Environment != _rootTrust.Environment)
            {
                throw new ReleaseContractException(
                    "RELEASE_KEYRING_ENVIRONMENT_MISMATCH",
                    "keyring environment does not match root trust");
            }
            if (!ReleaseKeyringCodec.VerifyRootSignature(keyring, _rootTrust))
            {
                throw new ReleaseContractException(
                    "RELEASE_KEYRING_SIGNATURE_INVALID",
                    "release keyring root signature is invalid");
            }
            return keyring;
        }

        public string MetadataKeyPem(ReleaseKeyring keyring, ReleaseMetadataV1 metadata)
        {
            if (keyring == null || metadata == null) return null;
            return KeyPem(
                keyring,
                metadata.KeyId,
                ReleaseTrustConstants.MetadataPurpose,
                metadata.SignedAt);
        }

        public string ManifestKeyPem(ReleaseKeyring keyring, PackageManifestV1 manifest)
        {
            if (keyring == null || manifest == null) return null;
            return KeyPem(
                keyring,
                manifest.KeyId,
                ReleaseTrustConstants.ManifestPurpose,
                manifest.SignedAt);
        }

        private static string KeyPem(
            ReleaseKeyring keyring,
            string keyId,
            string purpose,
            string signedAtText)
        {
            ReleaseKeyringKey key = null;
            foreach (var candidate in keyring.Keys)
            {
                if (candidate.KeyId == keyId)
                {
                    key = candidate;
                    break;
                }
            }
            if (key == null) return null;
            if (key.Purpose != purpose) return null;
            if (key.Status == "revoked") return null;
            var signedAt = DateTime.Parse(
                signedAtText,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            if (DateTime.Parse(key.ValidFrom,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal) > signedAt ||
                DateTime.Parse(key.ValidTo,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal) <= signedAt)
            {
                return null;
            }
            return ReleaseKeyringCodec.SpkiToPem(key.PublicKeySpki);
        }
    }
}

