using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using Moyu.Cdr.Cloud.Modules;

namespace Moyu.Cdr.Cloud.Releases
{
    // T4-08 卡 1：只做“发现并校验是否有更新”，不下载、不启动安装器。
    // Host 尚未进入 CorelDRAW 也可以调用；当前版本和 Host 版本由调用方传入。
    public enum ReleaseUpdateStatus
    {
        UpToDate,
        Available,
        Mandatory,
        Incompatible
    }

    public sealed class ReleaseUpdateCheck
    {
        public ReleaseUpdateStatus Status { get; set; }
        public string CurrentVersion { get; set; }
        public string CurrentHostVersion { get; set; }
        public string LatestVersion { get; set; }
        public long ReleaseSequence { get; set; }
        public ReleaseMetadataV1 Metadata { get; set; }
        public string DownloadPath { get; set; }
        public string Message { get; set; }
        public DateTime CheckedAt { get; set; }
    }

    public interface IReleaseFeedSource
    {
        // clientVersion 允许为空：客户端低于 minClientVersion 时服务端会返回 404，
        // 更新检查必须不带 clientVersion 取到候选，再在本地派生“强制更新”。
        string FetchLatest(string productId, string channel, string hostVersion, string clientVersion);
        string FetchKeyring();
    }

    public sealed class ReleaseFeedNotFoundException : Exception
    {
        public ReleaseFeedNotFoundException(string message) : base(message)
        {
        }
    }

    public sealed class ReleaseFeedException : Exception
    {
        public ReleaseFeedException(string code, string message, Exception inner)
            : base(message, inner)
        {
            Code = code;
        }

        public string Code { get; private set; }
    }

    // 公开 Release 接口不需要登录；这里只做 GET，不携带任何 token。
    // 生产环境强制 HTTPS，避免发布元数据在传输层被替换。
    public sealed class HttpReleaseFeedSource : IReleaseFeedSource
    {
        private readonly string _baseUrl;
        private readonly int _timeoutMilliseconds;
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        public HttpReleaseFeedSource(
            string baseUrl,
            int timeoutMilliseconds = 15000,
            bool allowInsecureLocalhost = false)
        {
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                throw new ArgumentException("Release base URL is required", "baseUrl");
            }
            var normalized = baseUrl.Trim().TrimEnd('/');
            var uri = new Uri(normalized);
            var isHttps = string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase);
            var isLocalHttp = string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase) &&
                              (uri.Host == "127.0.0.1" || uri.Host == "localhost");
            if (!isHttps && !(allowInsecureLocalhost && isLocalHttp))
            {
                throw new ArgumentException(
                    "Release base URL must use HTTPS; insecure HTTP is only allowed for localhost tests",
                    "baseUrl");
            }
            _baseUrl = normalized;
            _timeoutMilliseconds = timeoutMilliseconds <= 0 ? 15000 : timeoutMilliseconds;
        }

        public string BaseUrl
        {
            get { return _baseUrl; }
        }

        public string FetchLatest(
            string productId,
            string channel,
            string hostVersion,
            string clientVersion)
        {
            var query = new StringBuilder("?productId=" + Uri.EscapeDataString(productId) +
                                          "&channel=" + Uri.EscapeDataString(channel));
            if (!string.IsNullOrWhiteSpace(hostVersion))
            {
                query.Append("&hostVersion=").Append(Uri.EscapeDataString(hostVersion));
            }
            if (!string.IsNullOrWhiteSpace(clientVersion))
            {
                query.Append("&clientVersion=").Append(Uri.EscapeDataString(clientVersion));
            }
            return Get("/releases/latest" + query);
        }

        public string FetchKeyring()
        {
            return Get("/releases/keyring");
        }

        private string Get(string relativePath)
        {
            var request = (HttpWebRequest)WebRequest.Create(_baseUrl + relativePath);
            request.Method = "GET";
            request.Timeout = _timeoutMilliseconds;
            request.ReadWriteTimeout = _timeoutMilliseconds;
            request.Accept = "application/json";
            request.UserAgent = "DESIGNSTUDIO-CDR-UpdateChecker/0.1.0";
            // 公开接口不应被 3xx 带到其他 origin；也不允许自动重定向。
            request.AllowAutoRedirect = false;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    var text = ReadBody(response);
                    if (text.Length == 0)
                    {
                        throw new ReleaseFeedException(
                            "RELEASE_FEED_EMPTY",
                            "release feed returned an empty body",
                            null);
                    }
                    return text;
                }
            }
            catch (WebException exception)
            {
                var response = exception.Response as HttpWebResponse;
                if (response != null)
                {
                    using (response)
                    {
                        var text = ReadBody(response);
                        if (response.StatusCode == HttpStatusCode.NotFound)
                        {
                            throw new ReleaseFeedNotFoundException(
                                "release is not available for this product/channel/host");
                        }
                        throw new ReleaseFeedException(
                            "RELEASE_FEED_HTTP_" + (int)response.StatusCode,
                            "release feed returned HTTP " + (int)response.StatusCode + ": " + text,
                            exception);
                    }
                }
                throw new ReleaseFeedException(
                    "RELEASE_FEED_TRANSPORT",
                    "release feed request failed: " + exception.Message,
                    exception);
            }
        }

        private static string ReadBody(HttpWebResponse response)
        {
            using (var stream = response.GetResponseStream())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }
    }

    public sealed class ReleaseUpdateChecker
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private readonly ReleaseTrustStore _trustStore;
        private readonly IReleaseFeedSource _source;
        private readonly string _productId;
        private readonly string _channel;
        private readonly TimeSpan _clockSkew;

        public ReleaseUpdateChecker(
            ReleaseTrustStore trustStore,
            IReleaseFeedSource source,
            string productId = "prod_moyu",
            string channel = "stable",
            TimeSpan? clockSkew = null)
        {
            if (trustStore == null) throw new ArgumentNullException("trustStore");
            if (source == null) throw new ArgumentNullException("source");
            if (string.IsNullOrWhiteSpace(productId))
            {
                throw new ArgumentException("productId is required", "productId");
            }
            if (channel != "stable" && channel != "beta" && channel != "trial")
            {
                throw new ArgumentException("channel must be stable|beta|trial", "channel");
            }
            _trustStore = trustStore;
            _source = source;
            _productId = productId;
            _channel = channel;
            _clockSkew = clockSkew ?? TimeSpan.FromMinutes(5);
        }

        public ReleaseUpdateCheck Check(
            DateTime now,
            string currentVersion,
            string currentHostVersion)
        {
            if (string.IsNullOrWhiteSpace(currentVersion) ||
                string.IsNullOrWhiteSpace(currentHostVersion))
            {
                throw new ReleaseContractException(
                    "RELEASE_UPDATE_CONTEXT_INVALID",
                    "current client and host versions are required");
            }

            // 顺序很重要：先验证 keyring 根签名，再解析 latest 并用 keyring 选 key。
            // 任何一步失败都直接抛错，调用方不得降级成“无更新”。
            var keyring = _trustStore.LoadAndVerify(_source.FetchKeyring());
            string latestJson;
            try
            {
                latestJson = _source.FetchLatest(
                    _productId,
                    _channel,
                    currentHostVersion,
                    null);
            }
            catch (ReleaseFeedNotFoundException)
            {
                return new ReleaseUpdateCheck
                {
                    Status = ReleaseUpdateStatus.Incompatible,
                    CurrentVersion = currentVersion,
                    CurrentHostVersion = currentHostVersion,
                    Message = "当前 Host 版本不满足该发布通道的兼容要求。",
                    CheckedAt = now
                };
            }

            var latest = ReleaseJson.AsMap(
                ParseJson(latestJson),
                "RELEASE_FEED_INVALID",
                "latest release");
            var metadataObject = latest["metadata"];
            if (metadataObject == null)
            {
                throw new ReleaseContractException(
                    "RELEASE_FEED_INVALID",
                    "latest release is missing metadata");
            }
            var metadata = ReleaseMetadataCodec.Parse(Serializer.Serialize(metadataObject));
            if (metadata.ProductId != _productId)
            {
                throw new ReleaseContractException(
                    "RELEASE_PRODUCT_MISMATCH",
                    "release metadata productId mismatch");
            }
            if (metadata.Channel != _channel)
            {
                throw new ReleaseContractException(
                    "RELEASE_CHANNEL_MISMATCH",
                    "release metadata channel mismatch");
            }

            var keyPem = _trustStore.MetadataKeyPem(keyring, metadata);
            if (keyPem == null)
            {
                throw new ReleaseContractException(
                    "RELEASE_METADATA_KEY_UNAVAILABLE",
                    "release metadata key is missing, revoked, wrong purpose or outside its validity");
            }
            if (!ReleaseSignatureVerifier.VerifyMetadata(metadata, keyPem))
            {
                throw new ReleaseContractException(
                    "RELEASE_METADATA_SIGNATURE_INVALID",
                    "release metadata signature is invalid");
            }

            var signedAt = ParseUtc(metadata.SignedAt);
            var expiresAt = ParseUtc(metadata.ExpiresAt);
            if (signedAt > now + _clockSkew)
            {
                throw new ReleaseContractException(
                    "RELEASE_METADATA_SIGNED_IN_FUTURE",
                    "release metadata signedAt is in the future");
            }
            if (expiresAt <= now)
            {
                throw new ReleaseContractException(
                    "RELEASE_METADATA_EXPIRED",
                    "release metadata has expired");
            }

            var comparison = ModuleVersionComparer.Compare(metadata.Version, currentVersion);
            if (comparison <= 0)
            {
                return new ReleaseUpdateCheck
                {
                    Status = ReleaseUpdateStatus.UpToDate,
                    CurrentVersion = currentVersion,
                    CurrentHostVersion = currentHostVersion,
                    LatestVersion = metadata.Version,
                    ReleaseSequence = metadata.ReleaseSequence,
                    Metadata = metadata,
                    DownloadPath = metadata.PackageDownloadPath,
                    Message = "当前已是最新版本。",
                    CheckedAt = now
                };
            }

            if (ModuleVersionComparer.Compare(currentHostVersion, metadata.MinHostVersion) < 0)
            {
                return new ReleaseUpdateCheck
                {
                    Status = ReleaseUpdateStatus.Incompatible,
                    CurrentVersion = currentVersion,
                    CurrentHostVersion = currentHostVersion,
                    LatestVersion = metadata.Version,
                    ReleaseSequence = metadata.ReleaseSequence,
                    Metadata = metadata,
                    DownloadPath = metadata.PackageDownloadPath,
                    Message = "当前 Host 版本低于该发布要求，不能自动安装。",
                    CheckedAt = now
                };
            }

            var mandatory = ModuleVersionComparer.Compare(currentVersion, metadata.MinClientVersion) < 0;
            return new ReleaseUpdateCheck
            {
                Status = mandatory ? ReleaseUpdateStatus.Mandatory : ReleaseUpdateStatus.Available,
                CurrentVersion = currentVersion,
                CurrentHostVersion = currentHostVersion,
                LatestVersion = metadata.Version,
                ReleaseSequence = metadata.ReleaseSequence,
                Metadata = metadata,
                DownloadPath = metadata.PackageDownloadPath,
                Message = mandatory
                    ? "当前客户端版本低于最低要求，必须更新后才能继续使用。"
                    : "发现可用更新。",
                CheckedAt = now
            };
        }

        private static object ParseJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ReleaseContractException(
                    "RELEASE_FEED_INVALID",
                    "latest release JSON is required");
            }
            try
            {
                return Serializer.DeserializeObject(json);
            }
            catch (Exception)
            {
                throw new ReleaseContractException(
                    "RELEASE_FEED_INVALID",
                    "latest release JSON is malformed");
            }
        }

        private static DateTime ParseUtc(string value)
        {
            return DateTime.ParseExact(
                value,
                "yyyy-MM-dd'T'HH:mm:ss'Z'",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        }
    }
}
