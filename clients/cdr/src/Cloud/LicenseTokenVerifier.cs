using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Moyu.Cdr.Licensing;

namespace Moyu.Cdr.Cloud
{
    // C3-B client-side LicenseToken verification. The trust set is a read-only
    // license-keys.json deployed next to the assembly (public keys only). The
    // UI can never add, replace or remove trusted keys; a missing or invalid
    // trust set fails closed for every business command.
    public sealed class LicenseTokenVerifier
    {
        public const string ExpectedIssuer = "moyu-cloud";
        public const string ExpectedAudience = "moyu-plugin";
        public const string TrustFileName = "license-keys.json";
        private const int ClockSkewSeconds = 60;

        private static readonly Regex KidPattern =
            new Regex(@"^license-\d{4}-\d{2}$", RegexOptions.CultureInvariant);

        private readonly Dictionary<string, string> _publicKeysByKid;

        public LicenseTokenVerifier(IDictionary<string, string> publicKeysByKid)
        {
            _publicKeysByKid = new Dictionary<string, string>(StringComparer.Ordinal);
            if (publicKeysByKid == null) return;
            foreach (var pair in publicKeysByKid)
            {
                if (string.IsNullOrEmpty(pair.Key) || !KidPattern.IsMatch(pair.Key))
                {
                    throw new CloudApiException("LICENSE_TRUST_INVALID", "Untrusted kid format: " + pair.Key, 0, null);
                }
                if (string.IsNullOrWhiteSpace(pair.Value))
                {
                    throw new CloudApiException("LICENSE_TRUST_INVALID", "Empty public key for kid: " + pair.Key, 0, null);
                }
                // Parse eagerly so a corrupt trust file fails at load, not at first use.
                RsaPem.ParseSubjectPublicKeyInfo(pair.Value);
                _publicKeysByKid[pair.Key] = pair.Value;
            }
        }

        public bool IsConfigured
        {
            get { return _publicKeysByKid.Count > 0; }
        }

        public int KeyCount
        {
            get { return _publicKeysByKid.Count; }
        }

        // Loads the read-only trust file shipped with the package. Returns null
        // only when the file is absent; a present-but-invalid file throws.
        public static LicenseTokenVerifier TryLoadDefault()
        {
            var directory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            if (string.IsNullOrEmpty(directory)) return null;
            var path = Path.Combine(directory, TrustFileName);
            if (!File.Exists(path)) return null;
            return LoadFromFile(path);
        }

        public static LicenseTokenVerifier LoadFromFile(string path)
        {
            string text;
            try
            {
                text = File.ReadAllText(path);
            }
            catch (Exception exception)
            {
                throw new CloudApiException("LICENSE_TRUST_INVALID", "Cannot read license trust file: " + exception.Message, 0, null);
            }
            IDictionary<string, object> document;
            try
            {
                document = CloudJson.ParseObject(text);
            }
            catch (CloudApiException)
            {
                throw new CloudApiException("LICENSE_TRUST_INVALID", "License trust file is not a JSON object", 0, null);
            }
            var keys = CloudJson.GetArray(document, "keys");
            if (keys == null || keys.Count == 0)
            {
                throw new CloudApiException("LICENSE_TRUST_INVALID", "License trust file has no keys", 0, null);
            }
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var item in keys)
            {
                var entry = item as IDictionary<string, object>;
                if (entry == null)
                {
                    throw new CloudApiException("LICENSE_TRUST_INVALID", "License trust entry is not an object", 0, null);
                }
                var kid = CloudJson.GetString(entry, "kid");
                var pem = CloudJson.GetString(entry, "publicKeyPem");
                if (string.IsNullOrEmpty(kid) || string.IsNullOrWhiteSpace(pem))
                {
                    throw new CloudApiException("LICENSE_TRUST_INVALID", "License trust entry needs kid and publicKeyPem", 0, null);
                }
                map[kid] = pem;
            }
            return new LicenseTokenVerifier(map);
        }

        // Verifies signature and claims of a LicenseToken against the current
        // online status. Any failure throws LICENSE_TOKEN_INVALID (or
        // LICENSE_TRUST_MISSING when no keys are deployed) and must deny the
        // command; callers clear cached entitlements.
        public void Verify(string token, string productId, string deviceId, int revocationEpoch)
        {
            if (!IsConfigured)
            {
                throw new CloudApiException(
                    "LICENSE_TRUST_MISSING",
                    "No read-only license public keys are deployed with this build",
                    0,
                    null);
            }
            if (string.IsNullOrEmpty(token))
            {
                throw Invalid("LicenseToken is empty");
            }
            var parts = token.Split('.');
            if (parts.Length != 3)
            {
                throw Invalid("LicenseToken is not a compact JWT");
            }

            IDictionary<string, object> header;
            IDictionary<string, object> claims;
            byte[] signature;
            try
            {
                header = CloudJson.ParseObject(Encoding.UTF8.GetString(DecodeBase64Url(parts[0])));
                claims = CloudJson.ParseObject(Encoding.UTF8.GetString(DecodeBase64Url(parts[1])));
                signature = DecodeBase64Url(parts[2]);
            }
            catch (Exception)
            {
                throw Invalid("LicenseToken segments are not valid base64url JSON");
            }

            var alg = CloudJson.GetString(header, "alg");
            var typ = CloudJson.GetString(header, "typ");
            var kid = CloudJson.GetString(header, "kid");
            if (!string.Equals(alg, "RS256", StringComparison.Ordinal))
            {
                throw Invalid("LicenseToken alg must be RS256");
            }
            if (!string.Equals(typ, "JWT", StringComparison.Ordinal))
            {
                throw Invalid("LicenseToken typ must be JWT");
            }
            string pem;
            if (string.IsNullOrEmpty(kid) || !_publicKeysByKid.TryGetValue(kid, out pem))
            {
                throw Invalid("LicenseToken kid is not in the deployed trust set: " + (kid ?? "null"));
            }

            var signed = Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]);
            bool signatureOk;
            try
            {
                using (var rsa = new RSACryptoServiceProvider())
                {
                    rsa.ImportParameters(RsaPem.ParseSubjectPublicKeyInfo(pem));
                    signatureOk = rsa.VerifyData(signed, CryptoConfig.MapNameToOID("SHA256"), signature);
                }
            }
            catch (CryptographicException)
            {
                throw Invalid("LicenseToken signature could not be verified");
            }
            if (!signatureOk)
            {
                throw Invalid("LicenseToken signature mismatch");
            }

            if (!string.Equals(CloudJson.GetString(claims, "iss"), ExpectedIssuer, StringComparison.Ordinal))
            {
                throw Invalid("LicenseToken issuer mismatch");
            }
            if (!string.Equals(CloudJson.GetString(claims, "aud"), ExpectedAudience, StringComparison.Ordinal))
            {
                throw Invalid("LicenseToken audience mismatch");
            }
            if (!string.Equals(CloudJson.GetString(claims, "productId"), productId, StringComparison.Ordinal))
            {
                throw Invalid("LicenseToken productId mismatch");
            }
            if (!string.Equals(CloudJson.GetString(claims, "deviceId"), deviceId, StringComparison.Ordinal))
            {
                throw Invalid("LicenseToken deviceId mismatch");
            }
            if (string.IsNullOrEmpty(CloudJson.GetString(claims, "jti")))
            {
                throw Invalid("LicenseToken has no jti claim");
            }

            // 用可信时钟而不是 DateTimeOffset.UtcNow：进程的系统时间可能被
            // RunAsDate 之类的时间包装工具改到过去，那样按真实时间签发的票据
            // 会被误判成“尚未生效”，用户就只能反复重新登录。
            var now = (long)(TrustedClock.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            var exp = CloudJson.GetLong(claims, "exp", 0);
            if (exp <= 0 || now > exp + ClockSkewSeconds)
            {
                throw Invalid("LicenseToken is expired");
            }
            var nbf = CloudJson.GetLong(claims, "nbf", 0);
            if (nbf > 0 && now + ClockSkewSeconds < nbf)
            {
                throw Invalid("LicenseToken is not valid yet");
            }
            var epoch = CloudJson.GetInt(claims, "revocationEpoch", -1);
            if (epoch < 0 || epoch != revocationEpoch)
            {
                throw Invalid("LicenseToken revocationEpoch does not match the online status");
            }
        }

        private static CloudApiException Invalid(string reason)
        {
            return new CloudApiException("LICENSE_TOKEN_INVALID", reason, 0, null);
        }

        private static byte[] DecodeBase64Url(string value)
        {
            var text = value.Replace('-', '+').Replace('_', '/');
            switch (text.Length % 4)
            {
                case 2:
                    text += "==";
                    break;
                case 3:
                    text += "=";
                    break;
            }
            return Convert.FromBase64String(text);
        }
    }
}
