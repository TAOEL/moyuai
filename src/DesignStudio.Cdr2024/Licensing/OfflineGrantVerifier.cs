using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace DesignStudio.Cdr2024.Licensing
{
    public sealed class OfflineGrantVerifier
    {
        private static readonly HashSet<string> OnlineOnlyEntitlements =
            new HashSet<string>(StringComparer.Ordinal)
            {
                "admin",
                "ai.generate",
                "ai.publish",
                "cloud.ai",
                "cloud.collaboration",
                "cloud.sync"
            };

        private readonly IDictionary<string, string> _trustedPublicKeysPem;
        private readonly int _maxClockSkewSeconds;
        private readonly int _maxOfflineGraceSeconds;

        public OfflineGrantVerifier(
            IDictionary<string, string> trustedPublicKeysPem,
            int maxClockSkewSeconds = 60,
            int maxOfflineGraceSeconds = 604800)
        {
            if (trustedPublicKeysPem == null || trustedPublicKeysPem.Count == 0)
            {
                throw new ArgumentException("At least one offline public key must be trusted", "trustedPublicKeysPem");
            }
            _trustedPublicKeysPem = new Dictionary<string, string>(trustedPublicKeysPem, StringComparer.Ordinal);
            _maxClockSkewSeconds = Math.Max(0, maxClockSkewSeconds);
            _maxOfflineGraceSeconds = maxOfflineGraceSeconds;
        }

        public OfflineGrantVerification Verify(
            string token,
            OfflineGrantExpectation expectation,
            DateTime utcNow)
        {
            try
            {
                return VerifyInternal(token, expectation, utcNow);
            }
            catch (Exception exception)
            {
                return OfflineGrantVerification.Invalid("GRANT_INVALID", exception.Message);
            }
        }

        private OfflineGrantVerification VerifyInternal(
            string token,
            OfflineGrantExpectation expectation,
            DateTime utcNow)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                return OfflineGrantVerification.Invalid("GRANT_MISSING", "OfflineGrant is empty");
            }
            var parts = token.Split('.');
            if (parts.Length != 3)
            {
                return OfflineGrantVerification.Invalid("GRANT_MALFORMED", "OfflineGrant is not a compact JWT");
            }
            var header = JsonUtil.AsDictionary(JsonUtil.Deserialize(Base64Url.Decode(parts[0])));
            var algorithm = JsonUtil.GetString(header, "alg");
            var keyId = JsonUtil.GetString(header, "kid");
            if (!string.Equals(algorithm, "RS256", StringComparison.Ordinal))
            {
                return OfflineGrantVerification.Invalid("GRANT_ALGORITHM", "OfflineGrant alg must be RS256");
            }
            if (string.IsNullOrEmpty(keyId) || !keyId.StartsWith("offline-", StringComparison.Ordinal))
            {
                return OfflineGrantVerification.Invalid("GRANT_KID", "OfflineGrant kid is outside the offline namespace");
            }
            string publicKeyPem;
            if (!_trustedPublicKeysPem.TryGetValue(keyId, out publicKeyPem))
            {
                return OfflineGrantVerification.Invalid("GRANT_KID_UNTRUSTED", "OfflineGrant kid is not trusted");
            }

            var signedBytes = Encoding.UTF8.GetBytes(parts[0] + "." + parts[1]);
            var signature = Base64Url.Decode(parts[2]);
            using (var rsa = new RSACryptoServiceProvider())
            {
                rsa.ImportParameters(RsaPem.ParseSubjectPublicKeyInfo(publicKeyPem));
                if (!rsa.VerifyData(signedBytes, "SHA256", signature))
                {
                    return OfflineGrantVerification.Invalid("GRANT_SIGNATURE", "OfflineGrant signature is invalid");
                }
            }

            var payload = JsonUtil.AsDictionary(JsonUtil.Deserialize(Base64Url.Decode(parts[1])));
            var claims = ParseClaims(payload);
            if (claims == null)
            {
                return OfflineGrantVerification.Invalid("GRANT_CLAIMS", "OfflineGrant claims are malformed");
            }
            if (!string.Equals(claims.Issuer, "designstudio-cloud", StringComparison.Ordinal))
            {
                return OfflineGrantVerification.Invalid("GRANT_ISSUER", "OfflineGrant issuer mismatch");
            }
            if (!string.Equals(claims.Audience, "designstudio-offline-grant", StringComparison.Ordinal))
            {
                return OfflineGrantVerification.Invalid("GRANT_AUDIENCE", "OfflineGrant audience mismatch");
            }
            if (string.IsNullOrEmpty(claims.Subject) || string.IsNullOrEmpty(claims.Jti) ||
                string.IsNullOrEmpty(claims.LicenseId))
            {
                return OfflineGrantVerification.Invalid("GRANT_IDENTITY", "OfflineGrant identity claims are incomplete");
            }
            if (!string.Equals(claims.TokenUse, "offline-grant", StringComparison.Ordinal) ||
                !string.Equals(claims.GrantVersion, "1", StringComparison.Ordinal))
            {
                return OfflineGrantVerification.Invalid("GRANT_TOKEN_USE", "OfflineGrant tokenUse/grantVersion mismatch");
            }
            if (expectation != null)
            {
                if (!string.Equals(claims.ProductId, expectation.ProductId, StringComparison.Ordinal) ||
                    !string.Equals(claims.DeviceId, expectation.DeviceId, StringComparison.Ordinal))
                {
                    return OfflineGrantVerification.Invalid("GRANT_BINDING", "OfflineGrant is bound to another product or device");
                }
                if (!string.Equals(
                    claims.DeviceKeyFingerprint,
                    expectation.DeviceKeyFingerprint,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return OfflineGrantVerification.Invalid("GRANT_DEVICE_KEY", "Device key fingerprint mismatch");
                }
            }

            var nowSeconds = ToUnixSeconds(utcNow);
            if (claims.Exp != claims.OfflineUntil)
            {
                return OfflineGrantVerification.Invalid("GRANT_EXP", "OfflineGrant exp must equal offlineUntil");
            }
            if (claims.Nbf > nowSeconds + _maxClockSkewSeconds)
            {
                return OfflineGrantVerification.Invalid("GRANT_NOT_YET_VALID", "OfflineGrant is not yet valid");
            }
            if (claims.Exp <= nowSeconds)
            {
                return OfflineGrantVerification.Invalid("GRANT_EXPIRED", "OfflineGrant has expired");
            }
            if (claims.Iat != claims.ServerVerifiedAt)
            {
                return OfflineGrantVerification.Invalid("GRANT_IAT", "OfflineGrant iat must equal serverVerifiedAt");
            }
            if (claims.ServerVerifiedAt > nowSeconds + _maxClockSkewSeconds)
            {
                return OfflineGrantVerification.Invalid("GRANT_IAT_FUTURE", "OfflineGrant was issued in the future");
            }
            if (claims.OfflineGraceSeconds < 0 || claims.OfflineGraceSeconds > _maxOfflineGraceSeconds)
            {
                return OfflineGrantVerification.Invalid("GRANT_GRACE", "OfflineGrant grace exceeds the approved ceiling");
            }
            if (claims.OfflineUntil > claims.ServerVerifiedAt + claims.OfflineGraceSeconds + _maxClockSkewSeconds)
            {
                return OfflineGrantVerification.Invalid("GRANT_GRACE_WINDOW", "OfflineGrant outlives its grace window");
            }
            if (claims.LicenseExpiresAt.HasValue && claims.Exp > claims.LicenseExpiresAt.Value)
            {
                return OfflineGrantVerification.Invalid("GRANT_LICENSE_BOUND", "OfflineGrant outlives the license");
            }
            if (claims.RevocationEpoch < 0)
            {
                return OfflineGrantVerification.Invalid("GRANT_EPOCH", "OfflineGrant revocationEpoch is invalid");
            }
            if (claims.Entitlements == null || claims.Entitlements.Count == 0)
            {
                return OfflineGrantVerification.Invalid("GRANT_ENTITLEMENTS", "OfflineGrant has no offline entitlements");
            }
            foreach (var entitlement in claims.Entitlements)
            {
                if (string.IsNullOrEmpty(entitlement.Key) || OnlineOnlyEntitlements.Contains(entitlement.Key))
                {
                    return OfflineGrantVerification.Invalid(
                        "GRANT_ONLINE_ONLY_ENTITLEMENT",
                        "OfflineGrant contains an online-only entitlement");
                }
            }

            return new OfflineGrantVerification
            {
                IsValid = true,
                Code = "GRANT_VALID",
                Claims = claims
            };
        }

        private static OfflineGrantClaimsView ParseClaims(IDictionary<string, object> payload)
        {
            var audience = JsonUtil.GetString(payload, "aud");
            var jti = JsonUtil.GetString(payload, "jti");
            var tokenUse = JsonUtil.GetString(payload, "tokenUse");
            var grantVersion = JsonUtil.GetString(payload, "grantVersion");
            var productId = JsonUtil.GetString(payload, "productId");
            var licenseId = JsonUtil.GetString(payload, "licenseId");
            var deviceId = JsonUtil.GetString(payload, "deviceId");
            var fingerprint = JsonUtil.GetString(payload, "deviceKeyFingerprint");
            var serverVerifiedAt = JsonUtil.GetLong(payload, "serverVerifiedAt");
            var iat = JsonUtil.GetLong(payload, "iat");
            var nbf = JsonUtil.GetLong(payload, "nbf");
            var exp = JsonUtil.GetLong(payload, "exp");
            var offlineUntil = JsonUtil.GetLong(payload, "offlineUntil");
            var licenseExpiresAt = JsonUtil.GetNullableLong(payload, "licenseExpiresAt");
            var epoch = JsonUtil.GetInt(payload, "revocationEpoch");
            var grace = JsonUtil.GetInt(payload, "offlineGraceSeconds");
            if (audience == null || jti == null || tokenUse == null || grantVersion == null ||
                productId == null || licenseId == null || deviceId == null || fingerprint == null ||
                !serverVerifiedAt.HasValue || !iat.HasValue || !nbf.HasValue || !exp.HasValue ||
                !offlineUntil.HasValue || !epoch.HasValue || !grace.HasValue)
            {
                return null;
            }

            var entitlements = new List<LicenseEntitlement>();
            var rawEntitlements = JsonUtil.GetArray(payload, "entitlements");
            if (rawEntitlements != null)
            {
                foreach (var raw in rawEntitlements)
                {
                    var item = raw as IDictionary<string, object>;
                    if (item == null)
                    {
                        return null;
                    }
                    entitlements.Add(new LicenseEntitlement
                    {
                        Key = JsonUtil.GetString(item, "key"),
                        Value = item.ContainsKey("value") ? item["value"] : null
                    });
                }
            }

            return new OfflineGrantClaimsView
            {
                Issuer = JsonUtil.GetString(payload, "iss"),
                Audience = audience,
                Subject = JsonUtil.GetString(payload, "sub"),
                Jti = jti,
                TokenUse = tokenUse,
                GrantVersion = grantVersion,
                ProductId = productId,
                LicenseId = licenseId,
                DeviceId = deviceId,
                DeviceKeyFingerprint = fingerprint,
                Entitlements = entitlements,
                ServerVerifiedAt = serverVerifiedAt.Value,
                Iat = iat.Value,
                Nbf = nbf.Value,
                Exp = exp.Value,
                OfflineUntil = offlineUntil.Value,
                LicenseExpiresAt = licenseExpiresAt,
                RevocationEpoch = epoch.Value,
                OfflineGraceSeconds = grace.Value
            };
        }

        public static long ToUnixSeconds(DateTime utc)
        {
            if (utc.Kind != DateTimeKind.Utc)
            {
                utc = utc.ToUniversalTime();
            }
            return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }
    }

    public static class Base64Url
    {
        public static string Encode(byte[] value)
        {
            return Convert.ToBase64String(value)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        public static byte[] Decode(string value)
        {
            var padded = value.Replace('-', '+').Replace('_', '/');
            switch (padded.Length % 4)
            {
                case 2:
                    padded += "==";
                    break;
                case 3:
                    padded += "=";
                    break;
            }
            return Convert.FromBase64String(padded);
        }
    }

    internal static class JsonUtil
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        public static object Deserialize(byte[] payload)
        {
            return Serializer.DeserializeObject(Encoding.UTF8.GetString(payload));
        }

        public static IDictionary<string, object> AsDictionary(object value)
        {
            var dictionary = value as IDictionary<string, object>;
            if (dictionary == null)
            {
                throw new FormatException("Expected a JSON object");
            }
            return dictionary;
        }

        public static string GetString(IDictionary<string, object> value, string key)
        {
            object raw;
            return value.TryGetValue(key, out raw) ? raw as string : null;
        }

        public static string GetRequiredString(IDictionary<string, object> value, string key)
        {
            var text = GetString(value, key);
            if (string.IsNullOrEmpty(text))
            {
                throw new FormatException("Missing JSON string: " + key);
            }
            return text;
        }

        public static long? GetLong(IDictionary<string, object> value, string key)
        {
            object raw;
            if (!value.TryGetValue(key, out raw) || raw == null)
            {
                return null;
            }
            return Convert.ToInt64(raw, CultureInfo.InvariantCulture);
        }

        public static long? GetNullableLong(IDictionary<string, object> value, string key)
        {
            object raw;
            if (!value.TryGetValue(key, out raw) || raw == null)
            {
                return null;
            }
            return Convert.ToInt64(raw, CultureInfo.InvariantCulture);
        }

        public static int? GetInt(IDictionary<string, object> value, string key)
        {
            var raw = GetLong(value, key);
            return raw.HasValue ? (int)raw.Value : (int?)null;
        }

        public static object[] GetArray(IDictionary<string, object> value, string key)
        {
            object raw;
            return value.TryGetValue(key, out raw) ? raw as object[] : null;
        }
    }
}
