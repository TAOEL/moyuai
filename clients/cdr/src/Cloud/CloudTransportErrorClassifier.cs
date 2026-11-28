using System;
using System.Net;
using System.Security.Authentication;

namespace Moyu.Cdr.Cloud
{
    public enum CloudTransportFailureKind
    {
        NetworkUnavailable,
        Timeout,
        TlsCertificateInvalid,
        TlsProtocolRejected,
        Unknown
    }

    // 只有“明确断网/超时”才允许回退到离线 keyring 缓存。HTTPS 证书失败、
    // TLS 协议失败和未知错误都必须直接失败，避免把中间人/证书问题当成离线。
    public static class CloudTransportErrorClassifier
    {
        public static CloudTransportFailureKind Classify(WebException exception)
        {
            if (exception == null) return CloudTransportFailureKind.Unknown;
            if (exception.InnerException is AuthenticationException ||
                exception.Status == WebExceptionStatus.TrustFailure)
            {
                return CloudTransportFailureKind.TlsCertificateInvalid;
            }
            switch (exception.Status)
            {
                case WebExceptionStatus.NameResolutionFailure:
                case WebExceptionStatus.ConnectFailure:
                case WebExceptionStatus.ProxyNameResolutionFailure:
                    return CloudTransportFailureKind.NetworkUnavailable;
                case WebExceptionStatus.Timeout:
                    return CloudTransportFailureKind.Timeout;
                case WebExceptionStatus.SecureChannelFailure:
                    return CloudTransportFailureKind.TlsProtocolRejected;
                default:
                    return CloudTransportFailureKind.Unknown;
            }
        }

        public static string GetCode(CloudTransportFailureKind kind)
        {
            switch (kind)
            {
                case CloudTransportFailureKind.NetworkUnavailable:
                    return "NETWORK_UNAVAILABLE";
                case CloudTransportFailureKind.Timeout:
                    return "NETWORK_TIMEOUT";
                case CloudTransportFailureKind.TlsCertificateInvalid:
                    return "TLS_CERTIFICATE_INVALID";
                case CloudTransportFailureKind.TlsProtocolRejected:
                    return "TLS_PROTOCOL_REJECTED";
                default:
                    return "NETWORK_ERROR";
            }
        }

        public static bool AllowsCacheFallback(CloudApiException exception)
        {
            if (exception == null) return false;
            return string.Equals(exception.Code, "NETWORK_UNAVAILABLE", StringComparison.Ordinal) ||
                string.Equals(exception.Code, "NETWORK_TIMEOUT", StringComparison.Ordinal);
        }

        public static CloudApiException ToCloudException(WebException exception)
        {
            var kind = Classify(exception);
            return new CloudApiException(GetCode(kind), exception?.Message ?? "network error", 0, null);
        }
    }
}
