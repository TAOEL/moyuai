using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moyu.Cdr.Cloud;
using Moyu.Cdr.Licensing;

namespace Moyu.Cdr.Tests
{
    [TestClass]
    public sealed class LicenseTokenVerifierTests
    {
        private const string Kid = "license-2026-11";

        [TestMethod]
        public void VerifyAcceptsValidToken()
        {
            using (var rsa = new RSACryptoServiceProvider(2048))
            {
                var verifier = CreateVerifier(rsa);
                var token = CreateToken(rsa, revocationsEpoch: 3, expiresAt: DateTimeOffset.UtcNow.AddMinutes(5));

                verifier.Verify(token, "prod_moyu", "device-1", 3);
            }
        }

        [TestMethod]
        public void VerifyRejectsRevocationEpochMismatch()
        {
            using (var rsa = new RSACryptoServiceProvider(2048))
            {
                var verifier = CreateVerifier(rsa);
                var token = CreateToken(rsa, revocationsEpoch: 3, expiresAt: DateTimeOffset.UtcNow.AddMinutes(5));

                var error = Assert.ThrowsException<CloudApiException>(
                    () => verifier.Verify(token, "prod_moyu", "device-1", 4));

                Assert.AreEqual("LICENSE_TOKEN_INVALID", error.Code);
            }
        }

        [TestMethod]
        public void VerifyRejectsExpiredToken()
        {
            using (var rsa = new RSACryptoServiceProvider(2048))
            {
                var verifier = CreateVerifier(rsa);
                var token = CreateToken(rsa, revocationsEpoch: 3, expiresAt: DateTimeOffset.UtcNow.AddMinutes(-5));

                var error = Assert.ThrowsException<CloudApiException>(
                    () => verifier.Verify(token, "prod_moyu", "device-1", 3));

                Assert.AreEqual("LICENSE_TOKEN_INVALID", error.Code);
            }
        }

        [TestMethod]
        public void VerifyFailsClosedWhenNoTrustKeyIsDeployed()
        {
            var verifier = new LicenseTokenVerifier(new Dictionary<string, string>());

            var error = Assert.ThrowsException<CloudApiException>(
                () => verifier.Verify("a.b.c", "prod_moyu", "device-1", 0));

            Assert.AreEqual("LICENSE_TRUST_MISSING", error.Code);
        }

        private static LicenseTokenVerifier CreateVerifier(RSACryptoServiceProvider rsa)
        {
            var pem = RsaPem.ToSubjectPublicKeyInfoPem(rsa.ExportParameters(false));
            return new LicenseTokenVerifier(new Dictionary<string, string> { { Kid, pem } });
        }

        private static string CreateToken(RSACryptoServiceProvider rsa, int revocationsEpoch, DateTimeOffset expiresAt)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var header = "{\"alg\":\"RS256\",\"typ\":\"JWT\",\"kid\":\"" + Kid + "\"}";
            var claims = "{\"iss\":\"moyu-cloud\",\"aud\":\"moyu-plugin\",\"productId\":\"prod_moyu\"," +
                         "\"deviceId\":\"device-1\",\"jti\":\"jti-1\",\"exp\":" + expiresAt.ToUnixTimeSeconds() +
                         ",\"nbf\":" + (now - 60) + ",\"revocationEpoch\":" + revocationsEpoch + "}";
            var signingInput = Base64Url(Encoding.UTF8.GetBytes(header)) + "." +
                               Base64Url(Encoding.UTF8.GetBytes(claims));
            var signature = rsa.SignData(Encoding.ASCII.GetBytes(signingInput), "SHA256");
            return signingInput + "." + Base64Url(signature);
        }

        private static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
