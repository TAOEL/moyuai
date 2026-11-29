using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Moyu.Cdr.Cloud.Releases
{
    public sealed class ReleaseDownloadProgress
    {
        public long BytesReceived { get; set; }
        public long TotalBytes { get; set; }
        public int Attempt { get; set; }
    }

    public sealed class ReleaseDownloadResult
    {
        public string FilePath { get; set; }
        public long Size { get; set; }
        public string Sha256 { get; set; }
    }

    public sealed class ReleaseDownloadException : Exception
    {
        public ReleaseDownloadException(string code, string message, Exception inner)
            : base(message, inner)
        {
            Code = code;
        }

        public string Code { get; private set; }
    }

    public sealed class ReleaseArtifactResponse : IDisposable
    {
        private readonly HttpWebResponse _response;

        public ReleaseArtifactResponse(
            Stream stream,
            long? contentLength,
            int statusCode,
            HttpWebResponse response)
        {
            Stream = stream;
            ContentLength = contentLength;
            StatusCode = statusCode;
            _response = response;
        }

        public Stream Stream { get; private set; }
        public long? ContentLength { get; private set; }
        public int StatusCode { get; private set; }

        public void Dispose()
        {
            if (Stream != null)
            {
                try
                {
                    Stream.Dispose();
                }
                catch (IOException)
                {
                }
            }
            if (_response != null)
            {
                try
                {
                    _response.Dispose();
                }
                catch (Exception)
                {
                }
            }
        }
    }

    public interface IReleaseArtifactSource
    {
        // offset > 0 时请求 Range；服务端返回 200 表示不支持续传，下载器必须
        // 删除 partial 并从 0 重来，不能把两个区间拼成“完整包”。
        ReleaseArtifactResponse Open(Uri uri, long offset);
    }

    public sealed class HttpReleaseArtifactSource : IReleaseArtifactSource
    {
        private readonly int _timeoutMilliseconds;
        private readonly bool _allowInsecureLocalhost;

        public HttpReleaseArtifactSource(int timeoutMilliseconds = 60000, bool allowInsecureLocalhost = false)
        {
            _timeoutMilliseconds = timeoutMilliseconds <= 0 ? 60000 : timeoutMilliseconds;
            _allowInsecureLocalhost = allowInsecureLocalhost;
        }

        public ReleaseArtifactResponse Open(Uri uri, long offset)
        {
            ValidateUri(uri);
            var request = (HttpWebRequest)WebRequest.Create(uri);
            request.Method = "GET";
            request.Timeout = _timeoutMilliseconds;
            request.ReadWriteTimeout = _timeoutMilliseconds;
            request.AllowAutoRedirect = false;
            request.Accept = "application/octet-stream";
            request.UserAgent = "DESIGNSTUDIO-CDR-Updater/0.1.0";
            if (offset > 0)
            {
                request.AddRange(offset);
            }
            try
            {
                var response = (HttpWebResponse)request.GetResponse();
                var contentLength = response.ContentLength < 0 ? (long?)null : response.ContentLength;
                return new ReleaseArtifactResponse(
                    response.GetResponseStream(),
                    contentLength,
                    (int)response.StatusCode,
                    response);
            }
            catch (WebException exception)
            {
                var response = exception.Response as HttpWebResponse;
                if (response != null)
                {
                    using (response)
                    {
                        throw new ReleaseDownloadException(
                            "RELEASE_DOWNLOAD_HTTP_" + (int)response.StatusCode,
                            "release artifact download returned HTTP " + (int)response.StatusCode,
                            exception);
                    }
                }
                throw new ReleaseDownloadException(
                    "RELEASE_DOWNLOAD_TRANSPORT",
                    "release artifact download failed: " + exception.Message,
                    exception);
            }
        }

        private void ValidateUri(Uri uri)
        {
            if (uri == null) throw new ArgumentNullException("uri");
            if (string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return;
            if (_allowInsecureLocalhost &&
                string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase) &&
                (uri.Host == "127.0.0.1" || uri.Host == "localhost"))
            {
                return;
            }
            throw new ReleaseDownloadException(
                "RELEASE_DOWNLOAD_INSECURE_URL",
                "release artifact URL must use HTTPS",
                null);
        }
    }

    public sealed class ReleaseDownloader
    {
        private const int DefaultBufferSize = 64 * 1024;
        private const int DefaultMaxAttempts = 3;
        private readonly IReleaseArtifactSource _source;
        private readonly int _maxAttempts;
        private readonly int _bufferSize;
        private readonly bool _allowInsecureLocalhost;
        private readonly Func<string, string> _tempPathFactory;

        public ReleaseDownloader(
            IReleaseArtifactSource source,
            int maxAttempts = DefaultMaxAttempts,
            int bufferSize = DefaultBufferSize,
            bool allowInsecureLocalhost = false,
            Func<string, string> tempPathFactory = null)
        {
            if (source == null) throw new ArgumentNullException("source");
            _source = source;
            _maxAttempts = maxAttempts <= 0 ? DefaultMaxAttempts : maxAttempts;
            _bufferSize = bufferSize <= 0 ? DefaultBufferSize : bufferSize;
            _allowInsecureLocalhost = allowInsecureLocalhost;
            _tempPathFactory = tempPathFactory;
        }

        public ReleaseDownloadResult Download(
            Uri baseUri,
            ReleaseMetadataV1 metadata,
            string targetPath,
            IProgress<ReleaseDownloadProgress> progress,
            CancellationToken cancellationToken)
        {
            if (baseUri == null) throw new ArgumentNullException("baseUri");
            if (metadata == null) throw new ArgumentNullException("metadata");
            if (string.IsNullOrWhiteSpace(targetPath))
            {
                throw new ArgumentException("target path is required", "targetPath");
            }
            ValidateBaseUri(baseUri);
            var target = Path.GetFullPath(targetPath);
            if (!string.Equals(Path.GetExtension(target), ".exe", StringComparison.OrdinalIgnoreCase))
            {
                throw new ReleaseDownloadException(
                    "RELEASE_DOWNLOAD_TARGET_INVALID",
                    "verified installer target must be an .exe file",
                    null);
            }
            if (File.Exists(target))
            {
                throw new ReleaseDownloadException(
                    "RELEASE_DOWNLOAD_TARGET_EXISTS",
                    "target installer already exists; caller must choose a fresh path",
                    null);
            }
            var directory = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            // 临时文件不带 .exe 后缀，且名字不可预测；任何失败都必须删除。
            var temp = _tempPathFactory != null
                ? _tempPathFactory(target)
                : target + ".partial-" + Guid.NewGuid().ToString("N");
            Exception last = null;
            for (var attempt = 1; attempt <= _maxAttempts; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var uri = new Uri(baseUri, metadata.PackageDownloadPath);
                    var offset = File.Exists(temp) ? new FileInfo(temp).Length : 0;
                    if (offset > metadata.PackageSize)
                    {
                        Delete(temp);
                        offset = 0;
                    }
                    using (var response = _source.Open(uri, offset))
                    {
                        if (response.ContentLength == null)
                        {
                            throw new ReleaseDownloadException(
                                "RELEASE_DOWNLOAD_LENGTH_MISSING",
                                "release artifact response has no Content-Length",
                                null);
                        }
                        if (offset > 0 && response.StatusCode != 206)
                        {
                            // 服务端忽略 Range 时不能拼接旧 partial；清空后重试。
                            Delete(temp);
                            throw new ReleaseDownloadException(
                                "RELEASE_DOWNLOAD_RESUME_UNAVAILABLE",
                                "server did not honor range request",
                                null);
                        }
                        if (offset + response.ContentLength.Value != metadata.PackageSize)
                        {
                            throw new ReleaseDownloadException(
                                "RELEASE_DOWNLOAD_LENGTH_MISMATCH",
                                "Content-Length does not match release metadata size",
                                null);
                        }

                        using (var output = new FileStream(
                            temp,
                            FileMode.Append,
                            FileAccess.Write,
                            FileShare.None,
                            _bufferSize,
                            FileOptions.SequentialScan))
                        {
                            var buffer = new byte[_bufferSize];
                            var received = offset;
                            while (true)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                var read = response.Stream.Read(buffer, 0, buffer.Length);
                                if (read <= 0) break;
                                output.Write(buffer, 0, read);
                                received += read;
                                if (received > metadata.PackageSize)
                                {
                                    throw new ReleaseDownloadException(
                                        "RELEASE_DOWNLOAD_OVERSIZE",
                                        "release artifact exceeded declared size",
                                        null);
                                }
                                if (progress != null)
                                {
                                    progress.Report(new ReleaseDownloadProgress
                                    {
                                        BytesReceived = received,
                                        TotalBytes = metadata.PackageSize,
                                        Attempt = attempt
                                    });
                                }
                            }
                        }
                    }

                    var actual = new FileInfo(temp).Length;
                    if (actual != metadata.PackageSize)
                    {
                        throw new ReleaseDownloadException(
                            "RELEASE_DOWNLOAD_SIZE_MISMATCH",
                            "downloaded size does not match release metadata",
                            null);
                    }
                    var hash = Sha256File(temp);
                    if (!string.Equals(hash, metadata.PackageSha256, StringComparison.Ordinal))
                    {
                        throw new ReleaseDownloadException(
                            "RELEASE_DOWNLOAD_HASH_MISMATCH",
                            "downloaded SHA-256 does not match release metadata",
                            null);
                    }
                    if (File.Exists(target))
                    {
                        throw new ReleaseDownloadException(
                            "RELEASE_DOWNLOAD_TARGET_EXISTS",
                            "target installer appeared during download",
                            null);
                    }
                    File.Move(temp, target);
                    return new ReleaseDownloadResult
                    {
                        FilePath = target,
                        Size = actual,
                        Sha256 = hash
                    };
                }
                catch (OperationCanceledException)
                {
                    Delete(temp);
                    throw;
                }
                catch (Exception exception)
                {
                    last = exception;
                    if (attempt >= _maxAttempts)
                    {
                        Delete(temp);
                        if (exception is ReleaseDownloadException)
                        {
                            throw;
                        }
                        throw new ReleaseDownloadException(
                            "RELEASE_DOWNLOAD_FAILED",
                            "release artifact download failed: " + exception.Message,
                            exception);
                    }
                    // 可在下一次尝试中续传时保留 partial；如果异常本身要求重来，
                    // 上面的分支已经删除文件。
                }
            }
            Delete(temp);
            throw new ReleaseDownloadException(
                "RELEASE_DOWNLOAD_FAILED",
                "release artifact download failed",
                last);
        }

        private void ValidateBaseUri(Uri baseUri)
        {
            if (string.Equals(baseUri.Scheme, "https", StringComparison.OrdinalIgnoreCase)) return;
            if (_allowInsecureLocalhost &&
                string.Equals(baseUri.Scheme, "http", StringComparison.OrdinalIgnoreCase) &&
                (baseUri.Host == "127.0.0.1" || baseUri.Host == "localhost"))
            {
                return;
            }
            throw new ReleaseDownloadException(
                "RELEASE_DOWNLOAD_INSECURE_URL",
                "release base URL must use HTTPS",
                null);
        }

        private static string Sha256File(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var hash = sha.ComputeHash(stream);
                return ToHex(hash);
            }
        }

        private static string ToHex(byte[] bytes)
        {
            var builder = new StringBuilder(bytes.Length * 2);
            foreach (var value in bytes)
            {
                builder.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            }
            return builder.ToString();
        }

        private static void Delete(string path)
        {
            if (!File.Exists(path)) return;
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
