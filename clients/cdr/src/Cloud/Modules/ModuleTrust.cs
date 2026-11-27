using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud.Modules
{
    // T4-06：Manifest/keyring 的 C# 侧 canonical 实现。
    // 关键原则：签名只覆盖这里逐字节重建的 canonical bytes，绝不签原始 JSON 文本。
    public static class ModuleConstants
    {
        public const string ManifestSchema = "moyu.module.manifest.v1";
        public const string KeyringSchema = "moyu.module.keyring.v1";
        public const string Algorithm = "RSA-PSS-SHA256";
        public const int MaxPackageSize = 536870912;
        public const int SaltLength = 32;
        public const string ManifestHeader = "MOYU-MODULE-MANIFEST-V1";
        public const string KeyringHeader = "MOYU-MODULE-KEYRING-V1";
    }

    public sealed class ModuleHostCompatibility
    {
        public string Host { get; set; }
        public string MinHostVersion { get; set; }
        public string MinBridgeVersion { get; set; }
        public string Platform { get; set; }
        public string Arch { get; set; }
    }

    public sealed class ModuleManifestV1
    {
        public string Schema { get; set; }
        public string ModuleId { get; set; }
        public string Version { get; set; }
        public ModuleHostCompatibility HostCompatibility { get; set; }
        public string PackageFormat { get; set; }
        public string PackageHash { get; set; }
        public long PackageSize { get; set; }
        public string SignedAt { get; set; }
        public string Algorithm { get; set; }
        public string KeyId { get; set; }
        public string Signature { get; set; }
    }

    public sealed class ModuleKeyring
    {
        public string Schema { get; set; }
        public int Version { get; set; }
        public string GeneratedAt { get; set; }
        public string RootKeyId { get; set; }
        public IList<ModuleKey> Keys { get; set; }
        public ModuleRootSignature RootSignature { get; set; }
    }

    public sealed class ModuleKey
    {
        public string KeyId { get; set; }
        public string Algorithm { get; set; }
        public string PublicKeySpki { get; set; }
        public string Fingerprint { get; set; }
        public string Status { get; set; }
        public string ValidFrom { get; set; }
        public string ValidTo { get; set; }
        public string RevokedAt { get; set; }
        public string RevokedReason { get; set; }
    }

    public sealed class ModuleRootSignature
    {
        public string KeyId { get; set; }
        public string Algorithm { get; set; }
        public string Value { get; set; }
    }

    public sealed class ModuleTrustException : Exception
    {
        public ModuleTrustException(string code, string message) : base(message)
        {
            Code = code;
        }

        public string Code { get; private set; }
    }

    public static class ModuleBase64Url
    {
        public static byte[] Decode(string value, string label)
        {
            if (string.IsNullOrWhiteSpace(value)) throw Invalid(label + " is empty");
            if (value.IndexOf('=') >= 0 || value.IndexOf('+') >= 0 || value.IndexOf('/') >= 0)
            {
                throw Invalid(label + " must be base64url without padding");
            }
            try
            {
                var padded = value.Replace('-', '+').Replace('_', '/');
                switch (padded.Length % 4)
                {
                    case 2: padded += "=="; break;
                    case 3: padded += "="; break;
                    case 1: throw Invalid(label + " has invalid base64url length");
                }
                return Convert.FromBase64String(padded);
            }
            catch (FormatException)
            {
                throw Invalid(label + " is not valid base64url");
            }
        }

        public static string Encode(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static ModuleTrustException Invalid(string message)
        {
            return new ModuleTrustException("MANIFEST_INVALID", message);
        }
    }

    public static class ModuleManifestCodec
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly System.Text.RegularExpressions.Regex ModuleIdPattern =
            new System.Text.RegularExpressions.Regex(@"^[a-z][a-z0-9_.-]{2,63}$");
        private static readonly System.Text.RegularExpressions.Regex SemverPattern =
            new System.Text.RegularExpressions.Regex(@"^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$");
        private static readonly System.Text.RegularExpressions.Regex Sha256Pattern =
            new System.Text.RegularExpressions.Regex(@"^[a-f0-9]{64}$");
        private static readonly System.Text.RegularExpressions.Regex KeyIdPattern =
            new System.Text.RegularExpressions.Regex(@"^release-[0-9]{4}-[0-9]{2}$");
        private static readonly System.Text.RegularExpressions.Regex Base64UrlPattern =
            new System.Text.RegularExpressions.Regex(@"^[A-Za-z0-9_-]+$");
        private static readonly System.Text.RegularExpressions.Regex UtcSecondPattern =
            new System.Text.RegularExpressions.Regex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$");

        public static ModuleManifestV1 Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw Invalid("manifest JSON is required");
            if (json.IndexOf('\r') >= 0) throw Invalid("manifest JSON must not contain CR");
            object raw;
            try
            {
                raw = Serializer.DeserializeObject(json);
            }
            catch (Exception)
            {
                throw Invalid("manifest JSON is malformed");
            }
            var root = AsMap(raw, "manifest");
            RequireExactKeys(root, new[] { "schema", "moduleId", "version", "hostCompatibility", "packageFormat", "packageHash", "packageSize", "signedAt", "algorithm", "keyId", "signature" }, "manifest");
            var host = AsMap(root["hostCompatibility"], "hostCompatibility");
            RequireExactKeys(host, new[] { "host", "minHostVersion", "minBridgeVersion", "platform", "arch" }, "hostCompatibility");

            var manifest = new ModuleManifestV1
            {
                Schema = StringValue(root["schema"], "schema", 23, 23),
                ModuleId = PatternValue(root["moduleId"], "moduleId", ModuleIdPattern, 3, 64),
                Version = PatternValue(root["version"], "version", SemverPattern, 1, 64),
                HostCompatibility = new ModuleHostCompatibility
                {
                    Host = StringValue(host["host"], "hostCompatibility.host", 2, 3),
                    MinHostVersion = PatternValue(host["minHostVersion"], "hostCompatibility.minHostVersion", SemverPattern, 1, 40),
                    MinBridgeVersion = PatternValue(host["minBridgeVersion"], "hostCompatibility.minBridgeVersion", SemverPattern, 1, 40),
                    Platform = StringValue(host["platform"], "hostCompatibility.platform", 7, 7),
                    Arch = StringValue(host["arch"], "hostCompatibility.arch", 3, 3)
                },
                PackageFormat = StringValue(root["packageFormat"], "packageFormat", 3, 3),
                PackageHash = PatternValue(root["packageHash"], "packageHash", Sha256Pattern, 64, 64),
                PackageSize = LongValue(root["packageSize"], "packageSize"),
                SignedAt = UtcSecond(root["signedAt"], "signedAt"),
                Algorithm = StringValue(root["algorithm"], "algorithm", 14, 14),
                KeyId = PatternValue(root["keyId"], "keyId", KeyIdPattern, 15, 15),
                Signature = StringValue(root["signature"], "signature", 40, 8192)
            };

            if (manifest.Schema != ModuleConstants.ManifestSchema) throw Invalid("unsupported manifest schema");
            if (manifest.HostCompatibility.Host != "cdr" && manifest.HostCompatibility.Host != "ps" && manifest.HostCompatibility.Host != "ai")
                throw Invalid("hostCompatibility.host must be cdr|ps|ai");
            if (manifest.HostCompatibility.Platform != "windows") throw Invalid("platform must be windows");
            if (manifest.HostCompatibility.Arch != "x64") throw Invalid("arch must be x64");
            if (manifest.PackageFormat != "zip") throw Invalid("packageFormat must be zip");
            if (manifest.PackageSize < 1 || manifest.PackageSize > ModuleConstants.MaxPackageSize)
                throw Invalid("packageSize out of range");
            if (manifest.Algorithm != ModuleConstants.Algorithm) throw Invalid("algorithm must be RSA-PSS-SHA256");
            if (!Base64UrlPattern.IsMatch(manifest.Signature)) throw Invalid("signature must be base64url");
            return manifest;
        }

        public static byte[] Canonicalize(ModuleManifestV1 manifest)
        {
            if (manifest == null) throw Invalid("manifest is required");
            var host = manifest.HostCompatibility ?? throw Invalid("hostCompatibility is required");
            var lines = new[]
            {
                ModuleConstants.ManifestHeader,
                "schema=" + manifest.Schema,
                "moduleId=" + manifest.ModuleId,
                "version=" + manifest.Version,
                "host=" + host.Host,
                "minHostVersion=" + host.MinHostVersion,
                "minBridgeVersion=" + host.MinBridgeVersion,
                "platform=" + host.Platform,
                "arch=" + host.Arch,
                "packageFormat=" + manifest.PackageFormat,
                "packageHash=" + manifest.PackageHash,
                "packageSize=" + manifest.PackageSize.ToString(CultureInfo.InvariantCulture),
                "signedAt=" + manifest.SignedAt,
                "algorithm=" + manifest.Algorithm,
                "keyId=" + manifest.KeyId
            };
            return Encoding.UTF8.GetBytes(string.Join("\n", lines) + "\n");
        }

        private static ModuleTrustException Invalid(string message)
        {
            return new ModuleTrustException("MANIFEST_INVALID", message);
        }

        private static IDictionary<string, object> AsMap(object value, string label)
        {
            if (!(value is IDictionary<string, object> map)) throw Invalid(label + " must be an object");
            return map;
        }

        private static void RequireExactKeys(IDictionary<string, object> map, string[] expected, string label)
        {
            foreach (var key in map.Keys)
            {
                if (Array.IndexOf(expected, key) < 0) throw Invalid(label + " contains unknown field " + key);
            }
            foreach (var key in expected)
            {
                if (!map.ContainsKey(key)) throw Invalid(label + " is missing field " + key);
            }
        }

        private static string StringValue(object value, string label, int min, int max)
        {
            if (!(value is string)) throw Invalid(label + " must be a string");
            var text = (string)value;
            if (text.Length < min || text.Length > max) throw Invalid(label + " length out of range");
            if (text.IndexOf('\r') >= 0 || text.IndexOf('\n') >= 0 || text.IndexOf('\t') >= 0)
                throw Invalid(label + " must not contain CR/LF/tab");
            if (text.Trim() != text) throw Invalid(label + " must not have outer spaces");
            return text;
        }

        private static string PatternValue(object value, string label, System.Text.RegularExpressions.Regex pattern, int min, int max)
        {
            var text = StringValue(value, label, min, max);
            if (!pattern.IsMatch(text)) throw Invalid(label + " has invalid format");
            return text;
        }

        private static string UtcSecond(object value, string label)
        {
            var text = StringValue(value, label, 20, 20);
            if (!UtcSecondPattern.IsMatch(text)) throw Invalid(label + " must be UTC second");
            try
            {
                DateTime.ParseExact(text, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            }
            catch (FormatException)
            {
                throw Invalid(label + " is invalid");
            }
            return text;
        }

        private static long LongValue(object value, string label)
        {
            if (value is int) return (int)value;
            if (value is long) return (long)value;
            throw Invalid(label + " must be an integer");
        }
    }

    public static class ModuleKeyringCodec
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly System.Text.RegularExpressions.Regex RootKeyIdPattern =
            new System.Text.RegularExpressions.Regex(@"^root-[0-9]{4}$");
        private static readonly System.Text.RegularExpressions.Regex KeyIdPattern =
            new System.Text.RegularExpressions.Regex(@"^release-[0-9]{4}-[0-9]{2}$");
        private static readonly System.Text.RegularExpressions.Regex Base64UrlPattern =
            new System.Text.RegularExpressions.Regex(@"^[A-Za-z0-9_-]+$");
        private static readonly System.Text.RegularExpressions.Regex UtcSecondPattern =
            new System.Text.RegularExpressions.Regex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$");
        private static readonly System.Text.RegularExpressions.Regex ReasonPattern =
            new System.Text.RegularExpressions.Regex(@"^[A-Za-z0-9._:-]{1,80}$");

        public static ModuleKeyring Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw Invalid("keyring JSON is required");
            if (json.IndexOf('\r') >= 0) throw Invalid("keyring JSON must not contain CR");
            object raw;
            try
            {
                raw = Serializer.DeserializeObject(json);
            }
            catch (Exception)
            {
                throw Invalid("keyring JSON is malformed");
            }
            var root = AsMap(raw, "keyring");
            RequireExactKeys(root, new[] { "schema", "version", "generatedAt", "rootKeyId", "keys", "rootSignature" }, "keyring");
            var keyring = new ModuleKeyring
            {
                Schema = StringValue(root["schema"], "schema", 22, 22),
                Version = IntValue(root["version"], "version"),
                GeneratedAt = UtcSecond(root["generatedAt"], "generatedAt"),
                RootKeyId = StringValue(root["rootKeyId"], "rootKeyId", 9, 9),
                Keys = new List<ModuleKey>()
            };
            if (keyring.Schema != ModuleConstants.KeyringSchema) throw Invalid("unsupported keyring schema");
            if (keyring.Version < 1 || keyring.Version > 2147483647) throw Invalid("keyring version out of range");
            if (!RootKeyIdPattern.IsMatch(keyring.RootKeyId)) throw Invalid("rootKeyId is malformed");
            if (!(root["keys"] is object[] keys) || keys.Length < 1) throw Invalid("keys must be a non-empty array");
            var seen = new HashSet<string>();
            foreach (var rawKey in keys)
            {
                var map = AsMap(rawKey, "keyring key");
                RequireExactKeys(map, new[] { "keyId", "algorithm", "publicKeySpki", "fingerprint", "status", "validFrom", "validTo", "revokedAt", "revokedReason" }, "keyring key");
                var key = new ModuleKey
                {
                    KeyId = PatternValue(map["keyId"], "keyId", KeyIdPattern, 15, 15),
                    Algorithm = StringValue(map["algorithm"], "algorithm", 14, 14),
                    PublicKeySpki = StringValue(map["publicKeySpki"], "publicKeySpki", 100, 2048),
                    Fingerprint = StringValue(map["fingerprint"], "fingerprint", 43, 43),
                    Status = StringValue(map["status"], "status", 6, 8),
                    ValidFrom = UtcSecond(map["validFrom"], "validFrom"),
                    ValidTo = UtcSecond(map["validTo"], "validTo"),
                    RevokedAt = NullableString(map["revokedAt"], "revokedAt"),
                    RevokedReason = NullableString(map["revokedReason"], "revokedReason")
                };
                if (key.Algorithm != ModuleConstants.Algorithm) throw Invalid("key algorithm mismatch");
                if (!Base64UrlPattern.IsMatch(key.PublicKeySpki)) throw Invalid("publicKeySpki not base64url");
                var spki = ModuleBase64Url.Decode(key.PublicKeySpki, "publicKeySpki");
                if (spki.Length < 64 || spki.Length > 1024) throw Invalid("publicKeySpki DER size out of range");
                var fingerprint = ModuleBase64Url.Encode(SHA256.Create().ComputeHash(spki));
                if (key.Fingerprint != fingerprint) throw Invalid("fingerprint mismatch");
                if (key.Status != "active" && key.Status != "retired" && key.Status != "revoked")
                    throw Invalid("status must be active|retired|revoked");
                if (string.CompareOrdinal(key.ValidFrom, key.ValidTo) > 0) throw Invalid("validFrom after validTo");
                if (key.Status == "revoked")
                {
                    if (key.RevokedAt == null || key.RevokedReason == null) throw Invalid("revoked key needs revocation fields");
                    if (!ReasonPattern.IsMatch(key.RevokedReason)) throw Invalid("revokedReason malformed");
                }
                else if (key.RevokedAt != null || key.RevokedReason != null)
                {
                    throw Invalid("active/retired key must not carry revocation fields");
                }
                if (!seen.Add(key.KeyId)) throw Invalid("duplicate keyId");
                keyring.Keys.Add(key);
            }

            var signatureMap = AsMap(root["rootSignature"], "rootSignature");
            RequireExactKeys(signatureMap, new[] { "keyId", "algorithm", "value" }, "rootSignature");
            var signature = new ModuleRootSignature
            {
                KeyId = StringValue(signatureMap["keyId"], "rootSignature.keyId", 9, 9),
                Algorithm = StringValue(signatureMap["algorithm"], "rootSignature.algorithm", 14, 14),
                Value = StringValue(signatureMap["value"], "rootSignature.value", 40, 8192)
            };
            if (!RootKeyIdPattern.IsMatch(signature.KeyId) || signature.KeyId != keyring.RootKeyId)
                throw Invalid("rootSignature.keyId must equal rootKeyId");
            if (signature.Algorithm != ModuleConstants.Algorithm) throw Invalid("rootSignature algorithm mismatch");
            if (!Base64UrlPattern.IsMatch(signature.Value)) throw Invalid("rootSignature value not base64url");
            keyring.RootSignature = signature;
            return keyring;
        }

        public static byte[] Canonicalize(ModuleKeyring keyring)
        {
            if (keyring == null) throw Invalid("keyring is required");
            var sorted = new List<ModuleKey>(keyring.Keys ?? new List<ModuleKey>());
            sorted.Sort((left, right) => string.CompareOrdinal(left.KeyId, right.KeyId));
            var lines = new List<string>
            {
                ModuleConstants.KeyringHeader,
                "schema=" + keyring.Schema,
                "version=" + keyring.Version.ToString(CultureInfo.InvariantCulture),
                "generatedAt=" + keyring.GeneratedAt,
                "rootKeyId=" + keyring.RootKeyId
            };
            foreach (var key in sorted)
            {
                if (key.RevokedAt != null && key.RevokedReason != null && key.Status == "revoked")
                {
                    lines.Add("key=" + string.Join("|", new[]
                    {
                        key.KeyId, key.Algorithm, key.PublicKeySpki, key.Fingerprint, key.Status,
                        key.ValidFrom, key.ValidTo, key.RevokedAt, key.RevokedReason
                    }));
                }
                else
                {
                    lines.Add("key=" + string.Join("|", new[]
                    {
                        key.KeyId, key.Algorithm, key.PublicKeySpki, key.Fingerprint, key.Status,
                        key.ValidFrom, key.ValidTo, "-", "-"
                    }));
                }
            }
            return Encoding.UTF8.GetBytes(string.Join("\n", lines) + "\n");
        }

        public static bool VerifyRootSignature(ModuleKeyring keyring, IDictionary<string, string> rootPublicKeys)
        {
            if (keyring == null || rootPublicKeys == null) return false;
            var pem = rootPublicKeys[keyring.RootKeyId];
            if (string.IsNullOrWhiteSpace(pem)) return false;
            try
            {
                using (var rsa = ModulePublicKey.LoadSpkiOrPem(pem))
                {
                    var signature = ModuleBase64Url.Decode(keyring.RootSignature.Value, "rootSignature.value");
                    return rsa.VerifyData(Canonicalize(keyring), signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
                }
            }
            catch (CryptographicException)
            {
                return false;
            }
        }

        private static ModuleTrustException Invalid(string message)
        {
            return new ModuleTrustException("KEYRING_INVALID", message);
        }

        private static IDictionary<string, object> AsMap(object value, string label)
        {
            if (!(value is IDictionary<string, object> map)) throw Invalid(label + " must be an object");
            return map;
        }

        private static void RequireExactKeys(IDictionary<string, object> map, string[] expected, string label)
        {
            foreach (var key in map.Keys)
            {
                if (Array.IndexOf(expected, key) < 0) throw Invalid(label + " contains unknown field " + key);
            }
            foreach (var key in expected)
            {
                if (!map.ContainsKey(key)) throw Invalid(label + " is missing field " + key);
            }
        }

        private static string StringValue(object value, string label, int min, int max)
        {
            if (!(value is string)) throw Invalid(label + " must be a string");
            var text = (string)value;
            if (text.Length < min || text.Length > max) throw Invalid(label + " length out of range");
            if (text.IndexOf('\r') >= 0 || text.IndexOf('\n') >= 0 || text.IndexOf('\t') >= 0)
                throw Invalid(label + " must not contain CR/LF/tab");
            if (text.Trim() != text) throw Invalid(label + " must not have outer spaces");
            return text;
        }

        private static string PatternValue(object value, string label, System.Text.RegularExpressions.Regex pattern, int min, int max)
        {
            var text = StringValue(value, label, min, max);
            if (!pattern.IsMatch(text)) throw Invalid(label + " has invalid format");
            return text;
        }

        private static string UtcSecond(object value, string label)
        {
            var text = StringValue(value, label, 20, 20);
            if (!UtcSecondPattern.IsMatch(text)) throw Invalid(label + " must be UTC second");
            try
            {
                DateTime.ParseExact(text, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
            }
            catch (FormatException)
            {
                throw Invalid(label + " is invalid");
            }
            return text;
        }

        private static string NullableString(object value, string label)
        {
            if (value == null) return null;
            if (value is string && (string)value == "-") return null;
            return StringValue(value, label, 1, 80);
        }

        private static int IntValue(object value, string label)
        {
            if (value is int) return (int)value;
            if (value is long && (long)value <= int.MaxValue) return (int)(long)value;
            throw Invalid(label + " must be an integer");
        }
    }

    public static class ModuleSignatureVerifier
    {
        public static bool VerifyManifest(ModuleManifestV1 manifest, string publicKeyPemOrSpki)
        {
            try
            {
                using (var rsa = ModulePublicKey.LoadSpkiOrPem(publicKeyPemOrSpki))
                {
                    var signature = ModuleBase64Url.Decode(manifest.Signature, "signature");
                    return rsa.VerifyData(
                        ModuleManifestCodec.Canonicalize(manifest),
                        signature,
                        HashAlgorithmName.SHA256,
                        RSASignaturePadding.Pss);
                }
            }
            catch (CryptographicException)
            {
                return false;
            }
        }
    }

    public static class ModulePublicKey
    {
        // 目标 net48 没有 RSA.ImportSubjectPublicKeyInfo；这里手工解析 RSA SPKI
        // （SEQUENCE -> AlgorithmIdentifier + BIT STRING -> SEQUENCE -> modulus/exponent）。
        public static RSACng LoadSpkiOrPem(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new CryptographicException("public key is empty");
            var text = value.Trim();
            if (text.StartsWith("-----BEGIN", StringComparison.Ordinal))
            {
                var lines = text.Split('\n');
                var base64 = new StringBuilder();
                var inside = false;
                foreach (var line in lines)
                {
                    var trimmed = line.Trim();
                    if (trimmed.StartsWith("-----BEGIN", StringComparison.Ordinal)) { inside = true; continue; }
                    if (trimmed.StartsWith("-----END", StringComparison.Ordinal)) break;
                    if (inside) base64.Append(trimmed);
                }
                text = base64.ToString();
            }
            var der = Convert.FromBase64String(PadBase64(text.Replace('-', '+').Replace('_', '/')));
            var parameters = ParseRsaSubjectPublicKeyInfo(der);
            var rsa = new RSACng();
            rsa.ImportParameters(parameters);
            return rsa;
        }

        private static string PadBase64(string value)
        {
            var remainder = value.Length % 4;
            if (remainder == 1) throw new CryptographicException("public key base64url length invalid");
            if (remainder == 2) return value + "==";
            if (remainder == 3) return value + "=";
            return value;
        }

        public static RSAParameters ParseRsaSubjectPublicKeyInfo(byte[] der)
        {
            var outer = Read(der, 0);
            if (outer.Tag != 0x30) throw new CryptographicException("SPKI must start with SEQUENCE");
            var algorithm = Read(outer.Content, 0);
            if (algorithm.Tag != 0x30) throw new CryptographicException("SPKI algorithm missing");
            var bitString = Read(outer.Content, algorithm.End);
            if (bitString.Tag != 0x03) throw new CryptographicException("SPKI bit string missing");
            if (bitString.Content.Length < 2 || bitString.Content[0] != 0)
                throw new CryptographicException("SPKI bit string malformed");
            var inner = Read(bitString.Content, 1);
            if (inner.Tag != 0x30) throw new CryptographicException("RSA public key sequence missing");
            var modulus = Read(inner.Content, 0);
            var exponent = Read(inner.Content, modulus.End);
            if (modulus.Tag != 0x02 || exponent.Tag != 0x02)
                throw new CryptographicException("RSA public key integers missing");
            return new RSAParameters
            {
                Modulus = TrimLeadingZeros(modulus.Content),
                Exponent = TrimLeadingZeros(exponent.Content)
            };
        }

        private sealed class DerNode
        {
            public byte Tag;
            public byte[] Content;
            public int End;
        }

        private static DerNode Read(byte[] data, int offset)
        {
            if (offset >= data.Length) throw new CryptographicException("DER truncated");
            var tag = data[offset];
            var lengthByte = data[offset + 1];
            var cursor = offset + 2;
            int length;
            if ((lengthByte & 0x80) == 0)
            {
                length = lengthByte;
            }
            else
            {
                var count = lengthByte & 0x7f;
                if (count < 1 || count > 4) throw new CryptographicException("DER length invalid");
                length = 0;
                for (var i = 0; i < count; i += 1) length = (length << 8) | data[cursor++];
            }
            if (cursor + length > data.Length) throw new CryptographicException("DER content truncated");
            return new DerNode
            {
                Tag = tag,
                Content = Slice(data, cursor, length),
                End = cursor + length
            };
        }

        private static byte[] Slice(byte[] data, int offset, int length)
        {
            var result = new byte[length];
            Array.Copy(data, offset, result, 0, length);
            return result;
        }

        private static byte[] TrimLeadingZeros(byte[] value)
        {
            var index = 0;
            while (index < value.Length - 1 && value[index] == 0) index += 1;
            return Slice(value, index, value.Length - index);
        }
    }
}
