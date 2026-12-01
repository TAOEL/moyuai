using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace Moyu.Cdr.Cloud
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

        // 向服务端要一次真实时间：GET /health 不需要凭证，响应里的 Date 头
        // 由服务端进程生成，不受客户端被篡改的系统时间影响。
        // 探不到就返回 null，由调用方决定是否继续（不阻断主流程）。
        public DateTime? ProbeServerTime()
        {
            var request = (HttpWebRequest)WebRequest.Create(_baseUrl + "/health");
            request.Method = "GET";
            request.Timeout = 5000;
            request.ReadWriteTimeout = 5000;
            request.Accept = "application/json";
            request.UserAgent = "DESIGNSTUDIO-CDR/0.1.0";
            request.AllowAutoRedirect = false;
            request.ContentLength = 0;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    return ReadServerDate(response);
                }
            }
            catch (WebException exception)
            {
                // 非 2xx 也可能带 Date 头，能读到就用。
                var response = exception.Response as HttpWebResponse;
                if (response == null) return null;
                using (response)
                {
                    return ReadServerDate(response);
                }
            }
        }

        public CloudAuthResult Login(string email, string password)
        {
            var document = Post("/auth/login", new Dictionary<string, object>
            {
                { "email", email },
                { "password", password }
            }, null, null);
            return ParseAuthDocument(document, "Login");
        }

        // 注册契约与登录一致：成功直接返回 tokens + user，调用方不必再登录一次。
        // displayName 会先过服务端昵称合规校验，被拒时抛 INVALID_ARGUMENT。
        public CloudAuthResult Register(string email, string password, string displayName)
        {
            var document = Post("/auth/register", new Dictionary<string, object>
            {
                { "email", email },
                { "password", password },
                { "displayName", displayName }
            }, null, NewIdempotencyKey());
            return ParseAuthDocument(document, "Register");
        }

        // 202 空响应；服务端对不存在的邮箱也回 202，避免被用来探测账号是否注册。
        public void RequestPasswordReset(string email)
        {
            Post("/auth/password-reset/request", new Dictionary<string, object>
            {
                { "email", email }
            }, null, null);
        }

        // 204 空响应；令牌无效或过期会抛 INVALID_ARGUMENT / UNAUTHORIZED。
        public void ConfirmPasswordReset(string token, string newPassword)
        {
            Post("/auth/password-reset/confirm", new Dictionary<string, object>
            {
                { "token", token },
                { "newPassword", newPassword }
            }, null, null);
        }

        private static CloudAuthResult ParseAuthDocument(IDictionary<string, object> document, string operation)
        {
            var tokens = CloudJson.GetObject(document, "tokens");
            var user = CloudJson.GetObject(document, "user");
            if (tokens == null || user == null)
            {
                throw InvalidResponse(operation + " response is missing tokens or user");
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
            // 凭证类接口不允许幂等重放：同一个 refreshToken 只要出现第二次请求，
            // 服务端就按“令牌可能被窃取”拒绝（CREDENTIAL_REPLAY_REJECTED / SESSION_REUSE_DETECTED）。
            // 所以这里必须每次用新幂等键，并依靠 CloudLicenseService 的续期单飞锁
            // 保证同一时刻只有一个续期在跑，不能让两个线程同时拿旧 token 去换新的。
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

        public CloudLicenseInfo Ensure(
            string accessToken,
            string productId,
            string deviceId,
            string challengeId,
            string signature)
        {
            var document = Post("/licenses/ensure", new Dictionary<string, object>
            {
                { "productId", productId },
                { "deviceId", deviceId },
                { "challengeId", challengeId },
                { "signature", signature }
            }, accessToken, NewIdempotencyKey());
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
                RevocationEpoch = CloudJson.GetInt(license, "revocationEpoch"),
                Entitlements = ReadEntitlements(license),
                Modules = ReadModules(license),
                CorrelationId = CloudJson.GetString(document, "correlationId")
            };
        }

        public CloudModuleCatalog ListModules(string accessToken, string productId, string host)
        {
            var document = Get(
                "/modules/catalog?productId=" + Uri.EscapeDataString(productId) +
                "&host=" + Uri.EscapeDataString(host),
                accessToken);
            return new CloudModuleCatalog
            {
                ProductId = CloudJson.GetString(document, "productId"),
                Host = CloudJson.GetString(document, "host"),
                Modules = ReadModules(document),
                Entitlements = ReadEntitlements(document),
                CorrelationId = CloudJson.GetString(document, "correlationId")
            };
        }

        public IList<CloudPlanInfo> ListPlans(string accessToken)
        {
            var document = Get("/commerce/plans", accessToken);
            var rawItems = CloudJson.GetArray(document, "plans");
            var plans = new List<CloudPlanInfo>();
            if (rawItems == null) return plans;
            foreach (var raw in rawItems)
            {
                var item = raw as IDictionary<string, object>;
                if (item == null) continue;
                var moduleKeys = new List<string>();
                var modules = CloudJson.GetArray(item, "modules");
                if (modules != null)
                {
                    foreach (var moduleRaw in modules)
                    {
                        var module = moduleRaw as IDictionary<string, object>;
                        if (module != null) moduleKeys.Add(CloudJson.GetString(module, "key"));
                    }
                }
                plans.Add(new CloudPlanInfo
                {
                    Id = CloudJson.GetString(item, "id"),
                    Code = CloudJson.GetString(item, "code"),
                    Name = CloudJson.GetString(item, "name"),
                    Description = CloudJson.GetString(item, "description"),
                    PriceCents = CloudJson.GetInt(item, "priceCents"),
                    Currency = CloudJson.GetString(item, "currency"),
                    PeriodDays = CloudJson.GetInt(item, "periodDays"),
                    DeviceLimit = CloudJson.GetInt(item, "deviceLimit"),
                    ModuleKeys = moduleKeys
                });
            }
            return plans;
        }

        public CloudOrderInfo CreateOrder(string accessToken, string planId)
        {
            var document = Post("/commerce/orders", new Dictionary<string, object>
            {
                { "planId", planId }
            }, accessToken, NewIdempotencyKey());
            return new CloudOrderInfo
            {
                OrderId = CloudJson.GetString(document, "id"),
                PlanId = CloudJson.GetString(document, "planId"),
                Status = CloudJson.GetString(document, "status"),
                AmountCents = CloudJson.GetInt(document, "amountCents"),
                Currency = CloudJson.GetString(document, "currency"),
                CorrelationId = CloudJson.GetString(document, "correlationId")
            };
        }

        public IList<CloudSyncRecord> PullSync(string accessToken, string namespaceName)
        {
            var document = Get("/sync?namespace=" + Uri.EscapeDataString(namespaceName), accessToken);
            var items = CloudJson.GetArray(document, "records");
            var result = new List<CloudSyncRecord>();
            if (items == null)
            {
                return result;
            }
            foreach (var raw in items)
            {
                var item = raw as IDictionary<string, object>;
                if (item == null) continue;
                result.Add(new CloudSyncRecord
                {
                    Key = CloudJson.GetString(item, "key"),
                    Value = CloudJson.GetObject(item, "value"),
                    Revision = CloudJson.GetInt(item, "revision"),
                    UpdatedAt = ParseDate(CloudJson.GetString(item, "updatedAt"))
                });
            }
            return result;
        }

        public CloudSyncPushResult PushSync(
            string accessToken,
            string namespaceName,
            IList<CloudSyncRecord> records)
        {
            var encoded = new List<object>();
            foreach (var record in records)
            {
                encoded.Add(new Dictionary<string, object>
                {
                    { "key", record.Key },
                    { "value", record.Value },
                    { "baseRevision", record.Revision }
                });
            }
            var document = Post("/sync", new Dictionary<string, object>
            {
                { "namespace", namespaceName },
                { "records", encoded }
            }, accessToken, NewIdempotencyKey());
            var applied = new List<CloudSyncApplied>();
            var conflicts = new List<CloudSyncConflict>();
            var appliedItems = CloudJson.GetArray(document, "applied");
            if (appliedItems != null)
            {
                foreach (var raw in appliedItems)
                {
                    var item = raw as IDictionary<string, object>;
                    if (item == null) continue;
                    applied.Add(new CloudSyncApplied
                    {
                        Key = CloudJson.GetString(item, "key"),
                        Revision = CloudJson.GetInt(item, "revision")
                    });
                }
            }
            var conflictItems = CloudJson.GetArray(document, "conflicts");
            if (conflictItems != null)
            {
                foreach (var raw in conflictItems)
                {
                    var item = raw as IDictionary<string, object>;
                    if (item == null) continue;
                    conflicts.Add(new CloudSyncConflict
                    {
                        Key = CloudJson.GetString(item, "key"),
                        Revision = CloudJson.GetInt(item, "revision"),
                        Value = CloudJson.GetObject(item, "value")
                    });
                }
            }
            return new CloudSyncPushResult { Applied = applied, Conflicts = conflicts };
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
                RevocationEpoch = CloudJson.GetInt(license, "revocationEpoch"),
                Entitlements = ReadEntitlements(license),
                Modules = ReadModules(license),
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

        private static IList<CloudModuleInfo> ReadModules(IDictionary<string, object> source)
        {
            var items = CloudJson.GetArray(source, "modules");
            var output = new List<CloudModuleInfo>();
            if (items == null) return output;
            foreach (var raw in items)
            {
                var item = raw as IDictionary<string, object>;
                if (item == null) continue;
                var commands = new List<string>();
                var commandItems = CloudJson.GetArray(item, "commands");
                if (commandItems != null)
                {
                    foreach (var command in commandItems)
                    {
                        var text = command as string;
                        if (!string.IsNullOrWhiteSpace(text)) commands.Add(text);
                    }
                }
                CloudModuleRelease release = null;
                var releaseItem = CloudJson.GetObject(item, "latestRelease");
                if (releaseItem != null)
                {
                    var manifestObject = CloudJson.GetObject(releaseItem, "manifest");
                    release = new CloudModuleRelease
                    {
                        Version = CloudJson.GetString(releaseItem, "version"),
                        MinHostVersion = CloudJson.GetString(releaseItem, "minHostVersion"),
                        MinBridgeVersion = CloudJson.GetString(releaseItem, "minBridgeVersion"),
                        Sha256 = CloudJson.GetString(releaseItem, "sha256"),
                        SizeBytes = CloudJson.GetLong(releaseItem, "sizeBytes"),
                        ManifestJson = manifestObject == null ? null : Serializer.Serialize(manifestObject),
                        Signature = CloudJson.GetString(releaseItem, "signature"),
                        SignatureKeyId = CloudJson.GetString(releaseItem, "signatureKeyId"),
                        SignatureAlgorithm = CloudJson.GetString(releaseItem, "signatureAlgorithm"),
                        KeyringVersion = CloudJson.GetInt(releaseItem, "keyringVersion"),
                        SignedAt = ParseDate(CloudJson.GetString(releaseItem, "signedAt")),
                        DownloadTicket = CloudJson.GetString(releaseItem, "downloadTicket"),
                        DownloadExpiresAt = ParseDate(CloudJson.GetString(releaseItem, "downloadExpiresAt"))
                    };
                }
                output.Add(new CloudModuleInfo
                {
                    Key = CloudJson.GetString(item, "key"),
                    Name = CloudJson.GetString(item, "name"),
                    Host = CloudJson.GetString(item, "host"),
                    Description = CloudJson.GetString(item, "description"),
                    Free = CloudJson.GetBool(item, "free"),
                    Commands = commands,
                    State = CloudJson.GetString(item, "state"),
                    Source = CloudJson.GetString(item, "source"),
                    ValidTo = ParseDate(CloudJson.GetString(item, "validTo")),
                    CanExecute = CloudJson.GetBool(item, "canExecute"),
                    LatestRelease = release
                });
            }
            return output;
        }

        public IList<CloudReleaseItem> ListReleases(
            string accessToken,
            string productId,
            string hostVersion)
        {
            var path = "/releases?productId=" + Uri.EscapeDataString(productId);
            if (!string.IsNullOrWhiteSpace(hostVersion))
            {
                path += "&hostVersion=" + Uri.EscapeDataString(hostVersion);
            }
            var document = Get(path, accessToken);
            var rawItems = CloudJson.GetArray(document, "releases");
            var releases = new List<CloudReleaseItem>();
            if (rawItems == null) return releases;
            foreach (var raw in rawItems)
            {
                var item = raw as IDictionary<string, object>;
                if (item == null) continue;
                releases.Add(new CloudReleaseItem
                {
                    ReleaseId = CloudJson.GetString(item, "releaseId"),
                    Version = CloudJson.GetString(item, "version"),
                    Channel = CloudJson.GetString(item, "channel"),
                    MinHostVersion = CloudJson.GetString(item, "minHostVersion"),
                    Sha256 = CloudJson.GetString(item, "sha256"),
                    SizeBytes = CloudJson.GetLong(item, "sizeBytes"),
                    DownloadUrl = CloudJson.GetString(item, "downloadUrl"),
                    Notes = CloudJson.GetString(item, "notes"),
                    Withdrawn = CloudJson.GetBool(item, "withdrawn"),
                    PublishedAt = ParseDate(CloudJson.GetString(item, "publishedAt"))
                });
            }
            return releases;
        }

        public IList<CloudAnnouncementItem> ListAnnouncements(string accessToken, string productId)
        {
            var document = Get("/announcements?productId=" + Uri.EscapeDataString(productId), accessToken);
            var rawItems = CloudJson.GetArray(document, "announcements");
            var announcements = new List<CloudAnnouncementItem>();
            if (rawItems == null) return announcements;
            foreach (var raw in rawItems)
            {
                var item = raw as IDictionary<string, object>;
                if (item == null) continue;
                announcements.Add(new CloudAnnouncementItem
                {
                    AnnouncementId = CloudJson.GetString(item, "announcementId"),
                    Title = CloudJson.GetString(item, "title"),
                    Body = CloudJson.GetString(item, "body"),
                    Level = CloudJson.GetString(item, "level"),
                    Dismissible = CloudJson.GetBool(item, "dismissible", true),
                    StartsAt = ParseDate(CloudJson.GetString(item, "startsAt")),
                    EndsAt = ParseDate(CloudJson.GetString(item, "endsAt"))
                });
            }
            return announcements;
        }

        public CloudFeedbackResult SubmitFeedback(
            string accessToken,
            string category,
            string message,
            string appVersion,
            string hostVersion,
            string idempotencyKey)
        {
            var body = new Dictionary<string, object>
            {
                { "category", category },
                { "message", message },
                { "host", "cdr" }
            };
            if (!string.IsNullOrWhiteSpace(appVersion)) body["appVersion"] = appVersion;
            if (!string.IsNullOrWhiteSpace(hostVersion)) body["hostVersion"] = hostVersion;
            var key = string.IsNullOrWhiteSpace(idempotencyKey) ? NewIdempotencyKey() : idempotencyKey;
            var document = Post("/feedback", body, accessToken, key);
            return new CloudFeedbackResult
            {
                FeedbackId = CloudJson.GetString(document, "feedbackId"),
                ReceivedAt = ParseDate(CloudJson.GetString(document, "receivedAt")),
                CorrelationId = CloudJson.GetString(document, "correlationId")
            };
        }

        public string FetchKeyringJson()
        {
            var document = Get("/modules/keyring", null);
            return Serializer.Serialize(document);
        }

        public byte[] DownloadArtifact(string accessToken, string ticket)
        {
            if (string.IsNullOrWhiteSpace(ticket) || ticket.Length < 20 || ticket.Length > 4096)
            {
                throw new CloudApiException("INVALID_ARGUMENT", "download ticket is malformed", 400, null);
            }
            if (string.IsNullOrWhiteSpace(accessToken))
            {
                throw new CloudApiException("UNAUTHORIZED", "access token is required", 401, null);
            }
            var url = _baseUrl + "/modules/download/" + Uri.EscapeDataString(ticket);
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.Timeout = 60000;
            request.ReadWriteTimeout = 60000;
            request.Accept = "application/zip";
            request.UserAgent = "DESIGNSTUDIO-CDR/0.1.0";
            // 下载请求携带 Bearer token；禁止自动重定向，避免把凭据带到另一 origin。
            request.AllowAutoRedirect = false;
            request.Headers["Authorization"] = "Bearer " + accessToken;
            request.Headers["X-Correlation-Id"] = NewCorrelationId();
            request.ContentLength = 0;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var stream = response.GetResponseStream())
                using (var output = new MemoryStream())
                {
                    ReadServerDate(response);
                    if (stream != null)
                    {
                        stream.CopyTo(output);
                    }
                    if (output.Length == 0 || output.Length > 512L * 1024L * 1024L)
                    {
                        throw new CloudApiException("INVALID_RESPONSE", "artifact size is out of range", (int)response.StatusCode, null);
                    }
                    return output.ToArray();
                }
            }
            catch (WebException exception)
            {
                var response = exception.Response as HttpWebResponse;
                if (response == null)
                {
                    throw CloudTransportErrorClassifier.ToCloudException(exception);
                }
                ReadServerDate(response);
                var text = ReadBody(response);
                throw ParseError(response.StatusCode, text);
            }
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
            // 认证请求不允许跟随 3xx；否则 Authorization 可能被带到不同 origin。
            request.AllowAutoRedirect = false;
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
                    ReadServerDate(response);
                    var text = ReadBody(response);
                    return text.Length == 0 ? new Dictionary<string, object>() : CloudJson.ParseObject(text);
                }
            }
            catch (WebException exception)
            {
                var response = exception.Response as HttpWebResponse;
                if (response == null)
                {
                    throw CloudTransportErrorClassifier.ToCloudException(exception);
                }
                ReadServerDate(response);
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
                        CloudJson.GetString(error, "correlationId"),
                        ReadReasons(error));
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

        // 服务端只回原因类别（如 prohibited:fraud），不回显命中的违规词；
        // 这里原样取出，翻译成中文交给面板，不在客户端再判断内容。
        private static IReadOnlyList<string> ReadReasons(IDictionary<string, object> error)
        {
            var details = CloudJson.GetObject(error, "details");
            var items = CloudJson.GetArray(details, "reasons");
            if (items == null) return new string[0];
            var reasons = new List<string>();
            foreach (var item in items)
            {
                var reason = item as string;
                if (!string.IsNullOrWhiteSpace(reason)) reasons.Add(reason.Trim());
            }
            return reasons;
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

        // 读取响应里的 Date 头并校准可信时钟；读不到返回 null。
        // 为什么放在每个响应上：进程的系统时间可能被 RunAsDate 之类工具篡改，
        // 而服务端的 Date 头是真实时间，顺手校准一次几乎零成本。
        private static DateTime? ReadServerDate(HttpWebResponse response)
        {
            if (response == null) return null;
            string header;
            try
            {
                header = response.Headers["Date"];
            }
            catch (Exception)
            {
                return null;
            }
            if (string.IsNullOrWhiteSpace(header)) return null;
            DateTime parsed;
            if (!DateTime.TryParse(
                    header,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out parsed))
            {
                return null;
            }
            parsed = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            TrustedClock.Synchronize(parsed, "http-date");
            return parsed;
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
