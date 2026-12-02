using System.Net;
using System.Security.Authentication;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class CloudTransportErrorClassifierTests
    {
        [TestMethod]
        public void OnlyExplicitOfflineAndTimeoutAllowCacheFallback()
        {
            var offline = CloudTransportErrorClassifier.ToCloudException(
                new WebException("offline", WebExceptionStatus.NameResolutionFailure));
            Assert.AreEqual("NETWORK_UNAVAILABLE", offline.Code);
            Assert.IsTrue(CloudTransportErrorClassifier.AllowsCacheFallback(offline));

            var timeout = CloudTransportErrorClassifier.ToCloudException(
                new WebException("timeout", WebExceptionStatus.Timeout));
            Assert.AreEqual("NETWORK_TIMEOUT", timeout.Code);
            Assert.IsTrue(CloudTransportErrorClassifier.AllowsCacheFallback(timeout));
        }

        [TestMethod]
        public void CertificateAndUnknownFailuresDoNotAllowCacheFallback()
        {
            var certificate = CloudTransportErrorClassifier.ToCloudException(
                new WebException("cert", new AuthenticationException("certificate"), WebExceptionStatus.TrustFailure, null));
            Assert.AreEqual("TLS_CERTIFICATE_INVALID", certificate.Code);
            Assert.IsFalse(CloudTransportErrorClassifier.AllowsCacheFallback(certificate));

            var secureChannel = CloudTransportErrorClassifier.ToCloudException(
                new WebException("tls", WebExceptionStatus.SecureChannelFailure));
            Assert.AreEqual("TLS_PROTOCOL_REJECTED", secureChannel.Code);
            Assert.IsFalse(CloudTransportErrorClassifier.AllowsCacheFallback(secureChannel));

            var unknown = CloudTransportErrorClassifier.ToCloudException(
                new WebException("unknown", WebExceptionStatus.UnknownError));
            Assert.AreEqual("NETWORK_ERROR", unknown.Code);
            Assert.IsFalse(CloudTransportErrorClassifier.AllowsCacheFallback(unknown));
        }
    }
}
