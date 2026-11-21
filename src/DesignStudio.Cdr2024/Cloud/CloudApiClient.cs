using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace DesignStudio.Cdr2024.Cloud
{
    // Synchronous HTTP client for the v1 Cloud contract. It is intentionally
    // small and dependency-free so it can run inside the CDR 2024 .NET 4.8
    // process. Callers run it off the UI/COM thread.
    public sealed class CloudApiClient
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private readonly string _baseUrl;

        public CloudApiClient(string baseUrl)
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                throw new ArgumentException("Cloud base URL is required", "baseUrl");
            }
            var normalized = baseUrl.Trim().TrimEnd('/');
            var uri = new Uri(normalized);
            if (!string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Cloud base URL must use http or https", "baseUrl");
            }
            _baseUrl = normalized;
        }

        public string BaseUrl
        {
            get { return _baseUrl; }
        }

        public CloudAuthResult Login(string email, string password)
        {
            var document = Post("/auth/login", new Dictionary<string, object>
            {
                { "email", email },
                { "password", password }
            }, null, null);
            var tokens = CloudJson.GetObject(document, "tokens");
            var user = CloudJson.GetObject(document, "user");
            if (tokens == null || user == null)
            {
                throw InvalidResponse("Login response is missing tokens or user");
            }
            return new CloudAuthResult
            {
                AccessToken = CloudJson.GetString(tokens, "accessToken"),
                ExpiresIn = CloudJson.GetInt(tokens, "expiresIn"),
                RefreshToken = CloudJson.GetString(tokens, "refreshToken"),
                RefreshExpiresIn = CloudJson.GetInt(tokens, "refreshExpiresIn"),
                UserId = CloudJson.GetString(user, "userId"),
                Email = CloudJson.GetString(user, "email"),
                DisplayName = CloudJson.GetString(user, "displayName"),
                EmailVerified = CloudJson.GetBool(user, "emailVerified"),
                CorrelationId = CloudJson.GetString(document, "correlationId")
            };
        }

        public CloudAuthResult RefreshAccess(string refreshToken)
        {
            var document = Post("/auth/refresh", new Dictionary<string, object>
            {
                { "refreshToken", refreshToken }
            }, null, NewIdempotencyKey());
            var tokens = CloudJson.GetObject(document, "tokens");
            var user = CloudJson.GetObject(document, "user");
            if (tokens == null || user == null)
            {
                throw InvalidResponse("Refresh response is missing tokens or user");
            }
            return new CloudAuthResult
            {
                AccessToken = CloudJson.GetString(tokens, "accessToken"),
                ExpiresIn = CloudJson.GetInt(tokens, "expiresIn"),
                RefreshToken = CloudJson.GetString(tokens, "refreshToken"),
                RefreshExpiresIn = CloudJson.GetInt(tokens, "refreshExpiresIn"),
                UserId = CloudJson.GetString(user, "userId"),
                Email = CloudJson.GetString(user, "email"),
                DisplayName = CloudJson.GetString(user, "displayName"),
                EmailVerified = CloudJson.GetBool(user, "emailVerified"),
                CorrelationId = CloudJson.GetString(document, "correlationId")
            };
        }

        public CloudDeviceInfo RegisterDevice(
            string accessToken,
            string installId,
            string deviceName,
            string appVersion,
            string publicKeyBase64)
        {
            var document = Post("/devices/register", new Dictionary<string, object>
            {
                { "installId", installId },
                { "deviceName", deviceName },
                { "platform", "windows" },
                { "host", "cdr" },
                { "appVersion", appVersion },
                { "keyAlgorithm", "RS256" },
                { "publicKey", publicKeyBase64 }
            }, accessToken, NewIdempotencyKey());
            var device = CloudJson.GetObject(document, "device");
            if (device == null) throw InvalidResponse("Device register response is missing device");
            return new CloudDeviceInfo
            {
                DeviceId = CloudJson.GetString(device, "deviceId"),
                DeviceName = CloudJson.GetString(device, "deviceName"),
                Status = CloudJson.GetString(device, "status"),
                CorrelationId = CloudJson.GetString(document, "correlationId")
            };
        }

        public CloudChallengeInfo Challenge(string accessToken, string deviceId, string operation)
        {
            var encodedDevice = Uri.EscapeDataString(deviceId);
            var encodedOperation = Uri.EscapeDataString(operation);
            var document = Post(
                "/devices/" + encodedDevice + "/challenge?operation=" + encodedOperation,
                new Dictionary<string, object>(),
                accessToken,
                null);
            var challenge = CloudJson.GetObject(document, "challenge");
            if (challenge == null) throw InvalidResponse("Challenge response is missing challenge");
            return new CloudChallengeInfo
            {
                ChallengeId = CloudJson.GetString(challenge, "challengeId"),
                Nonce = CloudJson.GetString(challenge, "nonce"),
                Operation = CloudJson.GetString(challenge, "operation"),
                ExpiresAt = ParseDate(CloudJson.GetString(challenge, "expiresAt")),
                CorrelationId = CloudJson.GetString(document, "correlationId")
            };
        }

        public CloudLicenseInfo Activate(
            string accessToken,
            string productId,
            string deviceId,
            string challengeId,
            string signature,
            string authorizationSource,
            string activationCode)
        {
            var body = new Dictionary<string, object>
            {
                { "productId", productId },
                { "deviceId", deviceId },
                { "challengeId", challengeId },
                { "signature", signature },
                { "authorizationSource", authorizationSource }
            };
            if (!string.IsNullOrEmpty(activationCode))
            {
                body["activationCode"] = activationCode;
            }
            var document = Post("/licenses/activate", body, accessToken, NewIdempotencyKey());
            return ReadLicense(document);
        }

        public CloudLicenseInfo RefreshLicense(
            string accessToken,
            string productId,
            string deviceId,
            string challengeId,
            string signature,
            string licenseToken)
        {
            var document = Post("/licenses/refresh", new Dictionary<string, object>
            {
                { "productId", productId },
                { "deviceId", deviceId },
                { "challengeId", challengeId },
                { "signature", signature },
                { "licenseToken", licenseToken }
            }, accessToken, NewIdempotencyKey());
            return ReadLicense(document);
        }

        public CloudLicenseStatus Status(string accessToken, string productId, string deviceId)
        {
            var document = Get(
                "/licenses/status?productId=" + Uri.EscapeDataString(productId) +
                "&deviceId=" + Uri.EscapeDataString(deviceId),
                accessToken);
            var license = CloudJson.GetObject(document, "license");
            if (license == null) throw InvalidResponse("License status response is missing license");
            return new CloudLicenseStatus
            {
                LicenseId = CloudJson.GetString(license, "licenseId"),
                ProductId = CloudJson.GetString(license, "productId"),
                DeviceId = CloudJson.GetString(license, "deviceId"),
                Status = CloudJson.GetString(license, "status"),
                TokenExpiresAt = ParseDate(CloudJson.GetString(license, "tokenExpiresAt")),
                LastRefreshAt = ParseDate(CloudJson.GetString(license, "lastRefreshAt")),
                OfflineGraceSeconds = CloudJson.GetInt(license, "offlineGraceSeconds"),
                RevocationEpoch = CloudJson.GetInt(license, "revocationEpoch"),
                Entitlements = ReadEntitlements(license),
                CorrelationId = CloudJson.GetString(document, "correlationId")
            };
        }

        public CloudOfflineGrantInfo IssueOfflineGrant(
            string accessToken,
            string productId,
            string deviceId)
        {
            var document = Post("/licenses/offline-grant", new Dictionary<string, object>
            {
                { "productId", productId },
                { "deviceId", deviceId }
            }, accessToken, NewIdempotencyKey());
            var grant = CloudJson.GetObject(document, "grant");
            if (grant == null) throw InvalidResponse("OfflineGrant response is missing grant");
            return new CloudOfflineGrantInfo
            {
                GrantId = CloudJson.GetString(grant, "grantId"),
                OfflineGrant = CloudJson.GetString(grant, "offlineGrant"),
                OfflineKeyId = CloudJson.GetString(grant, "offlineKeyId"),
                OfflineUntil = ParseDate(CloudJson.GetString(grant, "offlineUntil")),
                LicenseExpiresAt = ParseDate(CloudJson.GetString(grant, "licenseExpiresAt")),
                OfflineGraceSeconds = CloudJson.GetInt(grant, "offlineGraceSeconds"),
                RevocationEpoch = CloudJson.GetInt(grant, "revocationEpoch"),
                Entitlements = ReadEntitlements(grant),
                CorrelationId = CloudJson.GetString(document, "correlationId")
            };
        }

        public void Logout(string accessToken)
        {
            Post("/auth/logout", new Dictionary<string, object>(), accessToken, null);
        }

        private CloudLicenseInfo ReadLicense(IDictionary<string, object> document)
        {
            var license = CloudJson.GetObject(document, "license");
            if (license == null) throw InvalidResponse("License response is missing license");
            return new CloudLicenseInfo
            {
                LicenseId = CloudJson.GetString(license, "licenseId"),
                ActivationId = CloudJson.GetString(license, "activationId"),
                Status = CloudJson.GetString(license, "status"),
                LicenseToken = CloudJson.GetString(license, "licenseToken"),
                TokenExpiresAt = ParseDate(CloudJson.GetString(license, "tokenExpiresAt")),
                OfflineGraceSeconds = CloudJson.GetInt(license, "offlineGraceSeconds"),
                RevocationEpoch = CloudJson.GetInt(license, "revocationEpoch"),
                Entitlements = ReadEntitlements(license),
                CorrelationId = CloudJson.GetString(document, "correlationId")
            };
        }

        private static IList<CloudEntitlement> ReadEntitlements(IDictionary<string, object> source)
        {
            var items = CloudJson.GetArray(source, "entitlements");
            var output = new List<CloudEntitlement>();
            if (items == null) return output;
            foreach (var raw in items)
            {
                var item = raw as IDictionary<string, object>;
                if (item == null) continue;
                output.Add(new CloudEntitlement
                {
                    Key = CloudJson.GetString(item, "key"),
                    Value = CloudJson.Get(item, "value")
                });
            }
            return output;
        }

        private IDictionary<string, object> Get(string relativePath, string accessToken)
        {
            return Execute("GET", relativePath, null, accessToken, null, null);
        }

        private IDictionary<string, object> Post(
            string relativePath,
            object body,
            string accessToken,
            string idempotencyKey)
        {
            return Execute("POST", relativePath, body, accessToken, idempotencyKey, null);
        }

        private IDictionary<string, object> Execute(
            string method,
            string relativePath,
            object body,
            string accessToken,
            string idempotencyKey,
            string correlationId)
        {
            var url = _baseUrl + relativePath;
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = method;
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            request.Accept = "application/json";
            request.UserAgent = "DESIGNSTUDIO-CDR/0.1.0";
            request.Headers["X-Correlation-Id"] = correlationId ?? NewCorrelationId();
            if (!string.IsNullOrEmpty(accessToken))
            {
                request.Headers["Authorization"] = "Bearer " + accessToken;
            }
            if (!string.IsNullOrEmpty(idempotencyKey))
            {
                request.Headers["Idempotency-Key"] = idempotencyKey;
            }
            if (body != null)
            {
                var payload = Encoding.UTF8.GetBytes(Serializer.Serialize(body));
                request.ContentType = "application/json; charset=utf-8";
                request.ContentLength = payload.Length;
                using (var stream = request.GetRequestStream())
                {
                    stream.Write(payload, 0, payload.Length);
                }
            }
            else
            {
                request.ContentLength = 0;
            }

            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    var text = ReadBody(response);
                    return text.Length == 0 ? new Dictionary<string, object>() : CloudJson.ParseObject(text);
                }
            }
            catch (WebException exception)
            {
                var response = exception.Response as HttpWebResponse;
                if (response == null)
                {
                    throw new CloudApiException(
                        "NETWORK_ERROR",
                        exception.Message,
                        0,
                        null);
                }
                var text = ReadBody(response);
                throw ParseError(response.StatusCode, text);
            }
        }

        private static CloudApiException ParseError(HttpStatusCode statusCode, string body)
        {
            try
            {
                var document = CloudJson.ParseObject(body);
                var error = CloudJson.GetObject(document, "error");
                if (error != null)
                {
                    return new CloudApiException(
                        CloudJson.GetString(error, "code") ?? "HTTP_ERROR",
                        CloudJson.GetString(error, "message") ?? ("HTTP " + (int)statusCode),
                        (int)statusCode,
                        CloudJson.GetString(error, "correlationId"));
                }
            }
            catch (Exception)
            {
                // Fall through to a generic status error.
            }
            return new CloudApiException(
                "HTTP_" + (int)statusCode,
                "Cloud request failed with HTTP " + (int)statusCode,
                (int)statusCode,
                null);
        }

        private static string ReadBody(WebResponse response)
        {
            using (var stream = response.GetResponseStream())
            {
                if (stream == null) return string.Empty;
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        private static DateTime? ParseDate(string value)
        {
            if (string.IsNullOrEmpty(value)) return null;
            DateTime parsed;
            if (!DateTime.TryParse(
                    value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out parsed))
            {
                return null;
            }
            return parsed.ToUniversalTime();
        }

        private static CloudApiException InvalidResponse(string message)
        {
            return new CloudApiException("INVALID_RESPONSE", message, 0, null);
        }

        private static string NewCorrelationId()
        {
            return "corr-cdr-" + Guid.NewGuid().ToString("N");
        }

        private static string NewIdempotencyKey()
        {
            return "cdr-" + Guid.NewGuid().ToString("N");
        }
    }
}
