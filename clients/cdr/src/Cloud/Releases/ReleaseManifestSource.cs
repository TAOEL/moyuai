using System;
using System.IO;
using System.Net;
using System.Text;

namespace Moyu.Cdr.Cloud.Releases
{
    /*
     * T4-08 卡 2 补充：Package Manifest 交付源。
     *
     * 背景：清单只存在于安装包内部（release-package-manifest.json），下载阶段读不到；
     * 服务端新增了只读 sidecar 接口 /releases/manifests/{packageManifestSha256}。
     * 客户端必须自己按签名 Metadata 里的摘要去拉，调用方不再能注入手写清单。
     */
    public interface IReleaseManifestSource
    {
        // 返回服务端原样交付的清单字节；摘要校验由验签环节负责，不在这里“信任并放过”。
        byte[] FetchManifest(string digest);
    }

    public sealed class ReleaseManifestSourceException : Exception
    {
        public ReleaseManifestSourceException(string code, string message, Exception inner)
            : base(message, inner)
        {
            Code = code;
        }

        public string Code { get; private set; }
    }

    // 与服务端 /releases/manifests/:sha256 对齐：公开只读、无 Token、不跟随重定向。
    public sealed class HttpReleaseManifestSource : IReleaseManifestSource
    {
        // 与服务器端 sidecar 大小预算保持一致，避免恶意超大响应把客户端内存打满。
        public const int MaxManifestBytes = 8 * 1024 * 1024;

        private readonly string _baseUrl;
        private readonly int _timeoutMilliseconds;

        public HttpReleaseManifestSource(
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
            // 清单是验签的信任输入，明文 HTTP 只允许本机测试使用。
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

        public byte[] FetchManifest(string digest)
        {
            if (!IsLowerHexDigest(digest))
            {
                // 摘要来自已验签的 Metadata；格式不对说明上游数据或调用方式有问题，直接拒绝。
                throw new ReleaseManifestSourceException(
                    "RELEASE_MANIFEST_DIGEST_INVALID",
                    "package manifest digest must be 64 lowercase hex characters",
                    null);
            }
            var request = (HttpWebRequest)WebRequest.Create(
                _baseUrl + "/releases/manifests/" + digest);
            request.Method = "GET";
            request.Timeout = _timeoutMilliseconds;
            request.ReadWriteTimeout = _timeoutMilliseconds;
            request.Accept = "application/json";
            request.UserAgent = "DESIGNSTUDIO-CDR-PackageAcquisition/0.1.0";
            request.AllowAutoRedirect = false;
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    return ReadBytes(response);
                }
            }
            catch (WebException exception)
            {
                var response = exception.Response as HttpWebResponse;
                if (response != null)
                {
                    using (response)
                    {
                        if (response.StatusCode == HttpStatusCode.NotFound)
                        {
                            throw new ReleaseManifestSourceException(
                                "RELEASE_MANIFEST_NOT_FOUND",
                                "package manifest is not published for this digest",
                                exception);
                        }
                        throw new ReleaseManifestSourceException(
                            "RELEASE_MANIFEST_HTTP_" + (int)response.StatusCode,
                            "package manifest request returned HTTP " + (int)response.StatusCode,
                            exception);
                    }
                }
                throw new ReleaseManifestSourceException(
                    "RELEASE_MANIFEST_TRANSPORT",
                    "package manifest request failed: " + exception.Message,
                    exception);
            }
        }

        private static byte[] ReadBytes(HttpWebResponse response)
        {
            var declared = response.ContentLength;
            if (declared > MaxManifestBytes)
            {
                throw new ReleaseManifestSourceException(
                    "RELEASE_MANIFEST_TOO_LARGE",
                    "package manifest response exceeds the size budget",
                    null);
            }
            using (var stream = response.GetResponseStream())
            using (var buffer = new MemoryStream())
            {
                if (stream == null)
                {
                    throw new ReleaseManifestSourceException(
                        "RELEASE_MANIFEST_EMPTY",
                        "package manifest response has no body",
                        null);
                }
                var chunk = new byte[16 * 1024];
                int read;
                // 不能只信 Content-Length：边读边计，超预算立刻中断。
                while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
                {
                    if (buffer.Length + read > MaxManifestBytes)
                    {
                        throw new ReleaseManifestSourceException(
                            "RELEASE_MANIFEST_TOO_LARGE",
                            "package manifest response exceeds the size budget",
                            null);
                    }
                    buffer.Write(chunk, 0, read);
                }
                var bytes = buffer.ToArray();
                if (bytes.Length == 0)
                {
                    throw new ReleaseManifestSourceException(
                        "RELEASE_MANIFEST_EMPTY",
                        "package manifest response is empty",
                        null);
                }
                return bytes;
            }
        }

        private static bool IsLowerHexDigest(string value)
        {
            if (value == null || value.Length != 64) return false;
            foreach (var c in value)
            {
                var isLowerHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!isLowerHex) return false;
            }
            return true;
        }
    }
}
