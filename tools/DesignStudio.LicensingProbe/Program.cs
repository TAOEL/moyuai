using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using DesignStudio.Cdr2024.Licensing;

namespace DesignStudio.LicensingProbe
{
    internal static class Program
    {
        private const string ProductId = "prod_designstudio";
        private const string DeviceId = "dev_offline_probe_01";
        private const string Kid = "offline-2026-11";
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();
        private static readonly List<string> Failures = new List<string>();

        private static int Main(string[] args)
        {
            if (args.Length == 2 && string.Equals(args[0], "--cloud", StringComparison.Ordinal))
            {
                return CloudProbe.Run(args[1]);
            }
            var root = Path.Combine(Path.GetTempPath(), "ds-licensing-probe-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                Run(root);
                if (args.Length > 0)
                {
                    VerifyExternalToken(args[0]);
                }
            }
            finally
            {
                try
                {
                    if (Directory.Exists(root))
                    {
                        Directory.Delete(root, true);
                    }
                }
                catch (IOException)
                {
                    // Temporary probe data is left to the OS if a file is still locked.
                }
            }

            if (Failures.Count > 0)
            {
                Console.WriteLine("FAIL");
                foreach (var failure in Failures)
                {
                    Console.WriteLine("- " + failure);
                }
                return 1;
            }
            Console.WriteLine("PASS");
            return 0;
        }

        private static void Run(string root)
        {
            var serverKey = new RSACryptoServiceProvider(2048);
            var publicPem = RsaPem.ToSubjectPublicKeyInfoPem(serverKey.ExportParameters(false));
            var verifier = new OfflineGrantVerifier(
                new Dictionary<string, string> { { Kid, publicPem } },
                60,
                604800);
            var deviceKeys = new DeviceKeyStore(Path.Combine(root, "device-key.dat"));
            var store = new OfflineLicenseStore(Path.Combine(root, "offline-grant.dat"));
            var now = DateTime.UtcNow;
            var clock = now;
            var manager = new OfflineLicenseManager(
                verifier,
                store,
                deviceKeys,
                ProductId,
                DeviceId,
                60,
                () => clock);
            var fingerprint = deviceKeys.Fingerprint();
            Check("device fingerprint", fingerprint.Length == 64, fingerprint);
            Check(
                "device proof",
                VerifyDeviceProof(deviceKeys),
                "RSA/SHA256 device proof signature");

            var validToken = BuildToken(serverKey, fingerprint, now, 604800, null, new[] { "core.app" });
            var installed = manager.InstallGrant(validToken, now);
            Check("install grant", installed.IsValid, installed.Code + ":" + installed.Message);
            var active = manager.Evaluate("core.app", now);
            Check("offline active", active.Status == OfflineLicenseStatus.Active, active.Status.ToString());
            Check(
                "state reload",
                store.Load() != null && store.Load().GrantId == installed.Claims.Jti,
                "DPAPI state reload");
            var encrypted = File.ReadAllBytes(store.FilePath);
            Check(
                "DPAPI at rest",
                !ContainsAscii(encrypted, validToken),
                "token plaintext absent from the protected state file");

            var broken = manager.Evaluate("cloud.ai", now);
            Check(
                "entitlement missing",
                broken.Status == OfflineLicenseStatus.EntitlementMissing,
                broken.Status.ToString());

            var wrongFingerprint = verifier.Verify(
                validToken,
                new OfflineGrantExpectation
                {
                    ProductId = ProductId,
                    DeviceId = DeviceId,
                    DeviceKeyFingerprint = new string('0', 64)
                },
                now);
            Check("device binding rejection", wrongFingerprint.Code == "GRANT_DEVICE_KEY", wrongFingerprint.Code);

            var tampered = validToken.Substring(0, validToken.Length - 2) + "AA";
            var tamperedResult = verifier.Verify(
                tampered,
                new OfflineGrantExpectation
                {
                    ProductId = ProductId,
                    DeviceId = DeviceId,
                    DeviceKeyFingerprint = fingerprint
                },
                now);
            Check("signature rejection", tamperedResult.Code == "GRANT_SIGNATURE", tamperedResult.Code);

            var onlineOnly = verifier.Verify(
                BuildToken(serverKey, fingerprint, now, 604800, null, new[] { "cloud.ai" }),
                new OfflineGrantExpectation
                {
                    ProductId = ProductId,
                    DeviceId = DeviceId,
                    DeviceKeyFingerprint = fingerprint
                },
                now);
            Check("online-only rejection", onlineOnly.Code == "GRANT_ONLINE_ONLY_ENTITLEMENT", onlineOnly.Code);

            var outlivesLicense = verifier.Verify(
                BuildToken(serverKey, fingerprint, now, 604800, OfflineGrantVerifier.ToUnixSeconds(now.AddHours(1)), new[] { "core.app" }, false),
                new OfflineGrantExpectation
                {
                    ProductId = ProductId,
                    DeviceId = DeviceId,
                    DeviceKeyFingerprint = fingerprint
                },
                now);
            Check("license bound rejection", outlivesLicense.Code == "GRANT_LICENSE_BOUND", outlivesLicense.Code);

            clock = now.AddHours(10);
            var later = manager.Evaluate("core.app", clock);
            Check("clock advance", later.Status == OfflineLicenseStatus.Active, later.Status.ToString());
            clock = now.AddHours(9);
            var rollback = manager.Evaluate("core.app", clock);
            Check("clock rollback", rollback.Status == OfflineLicenseStatus.ClockRollback, rollback.Status.ToString());

            clock = now.AddDays(8);
            var expired = manager.Evaluate("core.app", clock);
            Check("offline expiry", expired.Status == OfflineLicenseStatus.Expired, expired.Status.ToString());

            clock = now;
            var refreshedToken = BuildToken(serverKey, fingerprint, now, 604800, null, new[] { "core.app" });
            manager.InstallGrant(refreshedToken, now);
            var epochAdvanced = manager.ApplyOnlineSnapshot(
                new OnlineLicenseSnapshot
                {
                    LicenseId = "lic_offline_probe_01",
                    ProductId = ProductId,
                    RevocationEpoch = 1,
                    LicenseActive = true
                },
                now);
            Check(
                "online epoch revocation",
                epochAdvanced.Status == OfflineLicenseStatus.Revoked &&
                store.Load() == null,
                epochAdvanced.Status.ToString());

            manager.InstallGrant(refreshedToken, now);
            var revoked = manager.ApplyOnlineSnapshot(
                new OnlineLicenseSnapshot
                {
                    LicenseId = "lic_offline_probe_01",
                    ProductId = ProductId,
                    RevocationEpoch = 0,
                    LicenseActive = true,
                    Revoked = true
                },
                now);
            Check(
                "online revocation sync",
                revoked.Status == OfflineLicenseStatus.Revoked && store.Load() == null,
                revoked.Status.ToString());

            var graceTooLong = verifier.Verify(
                BuildToken(serverKey, fingerprint, now, 604801, null, new[] { "core.app" }),
                new OfflineGrantExpectation
                {
                    ProductId = ProductId,
                    DeviceId = DeviceId,
                    DeviceKeyFingerprint = fingerprint
                },
                now);
            Check("grace ceiling rejection", graceTooLong.Code == "GRANT_GRACE", graceTooLong.Code);

            var wrongIssuer = verifier.Verify(
                BuildToken(serverKey, fingerprint, now, 604800, null, new[] { "core.app" }, true, "other-cloud"),
                new OfflineGrantExpectation
                {
                    ProductId = ProductId,
                    DeviceId = DeviceId,
                    DeviceKeyFingerprint = fingerprint
                },
                now);
            Check("issuer rejection", wrongIssuer.Code == "GRANT_ISSUER", wrongIssuer.Code);

            var futureIssued = verifier.Verify(
                BuildToken(
                    serverKey,
                    fingerprint,
                    now,
                    604800,
                    null,
                    new[] { "core.app" },
                    true,
                    "designstudio-cloud",
                    OfflineGrantVerifier.ToUnixSeconds(now.AddHours(2)),
                    OfflineGrantVerifier.ToUnixSeconds(now)),
                new OfflineGrantExpectation
                {
                    ProductId = ProductId,
                    DeviceId = DeviceId,
                    DeviceKeyFingerprint = fingerprint
                },
                now);
            Check("future issuance rejection", futureIssued.Code == "GRANT_IAT_FUTURE", futureIssued.Code);

            var epochOne = BuildToken(serverKey, fingerprint, now, 604800, null, new[] { "core.app" }, true, "designstudio-cloud", null, null, 1);
            var installedEpochOne = manager.InstallGrant(epochOne, now);
            var staleEpoch = manager.InstallGrant(validToken, now);
            Check(
                "revocation epoch regression",
                installedEpochOne.IsValid &&
                staleEpoch.Code == "REVOCATION_EPOCH_REGRESSION" &&
                store.Load().RevocationEpoch == 1,
                staleEpoch.Code);

            Check(
                "no plaintext credential files",
                File.Exists(deviceKeys.FilePath) &&
                !ContainsAscii(File.ReadAllBytes(deviceKeys.FilePath), "PRIVATE KEY"),
                "device key XML is DPAPI protected");
        }

        private static void VerifyExternalToken(string file)
        {
            var document = Serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
            var token = (string)document["token"];
            var publicKeyPem = (string)document["publicKeyPem"];
            var kid = (string)document["kid"];
            var productId = (string)document["productId"];
            var deviceId = (string)document["deviceId"];
            var fingerprint = (string)document["deviceKeyFingerprint"];
            var verifier = new OfflineGrantVerifier(
                new Dictionary<string, string> { { kid, publicKeyPem } },
                60,
                604800);
            var result = verifier.Verify(
                token,
                new OfflineGrantExpectation
                {
                    ProductId = productId,
                    DeviceId = deviceId,
                    DeviceKeyFingerprint = fingerprint
                },
                DateTime.UtcNow);
            Check(
                "node-to-csharp offline grant interop",
                result.IsValid,
                result.Code + ":" + (result.Claims == null ? string.Empty : result.Claims.Jti));
            if (result.IsValid)
            {
                Check(
                    "interop claims",
                    result.Claims.Audience == "designstudio-offline-grant" &&
                    result.Claims.Exp == result.Claims.OfflineUntil &&
                    result.Claims.OfflineGraceSeconds <= 604800,
                    result.Claims.OfflineGraceSeconds.ToString());
            }
        }

        private static bool VerifyDeviceProof(DeviceKeyStore deviceKeys)
        {
            const string canonical =
                "DESIGNSTUDIO-DEVICE-PROOF-V1\nlicense.refresh\nchal_probe\nnonce_probe\ndev_offline_probe_01\nprod_designstudio\nlt_probe";
            var signature = deviceKeys.SignCanonical(canonical);
            var valid = DeviceKeyStore.VerifyCanonical(deviceKeys.PublicKeyBase64(), canonical, signature);
            var other = new RSACryptoServiceProvider(2048);
            var wrong = DeviceKeyStore.VerifyCanonical(
                RsaPem.ToSubjectPublicKeyInfoPem(other.ExportParameters(false)),
                canonical,
                signature);
            return valid && !wrong;
        }

        private static string BuildToken(
            RSACryptoServiceProvider serverKey,
            string fingerprint,
            DateTime now,
            int graceSeconds,
            long? licenseExpiresAt,
            string[] entitlements,
            bool boundByLicense = true,
            string issuer = "designstudio-cloud",
            long? verifiedAtOverride = null,
            long? nbfOverride = null,
            int revocationEpoch = 0)
        {
            var verifiedAt = verifiedAtOverride ?? OfflineGrantVerifier.ToUnixSeconds(now);
            var nbf = nbfOverride ?? verifiedAt;
            var offlineUntil = boundByLicense && licenseExpiresAt.HasValue
                ? Math.Min(verifiedAt + graceSeconds, licenseExpiresAt.Value)
                : verifiedAt + graceSeconds;
            var entitlementList = new List<object>();
            foreach (var entitlement in entitlements)
            {
                entitlementList.Add(new Dictionary<string, object>
                {
                    { "key", entitlement },
                    { "value", true }
                });
            }
            var claims = new Dictionary<string, object>
            {
                { "iss", issuer },
                { "aud", "designstudio-offline-grant" },
                { "sub", "usr_offline_probe_01" },
                { "jti", "og_probe_" + Guid.NewGuid().ToString("N").Substring(0, 12) },
                { "tokenUse", "offline-grant" },
                { "grantVersion", "1" },
                { "productId", ProductId },
                { "licenseId", "lic_offline_probe_01" },
                { "deviceId", DeviceId },
                { "deviceKeyFingerprint", fingerprint },
                { "entitlements", entitlementList },
                { "serverVerifiedAt", verifiedAt },
                { "iat", verifiedAt },
                { "nbf", nbf },
                { "exp", offlineUntil },
                { "offlineUntil", offlineUntil },
                { "licenseExpiresAt", licenseExpiresAt.HasValue ? (object)licenseExpiresAt.Value : null },
                { "revocationEpoch", revocationEpoch },
                { "offlineGraceSeconds", graceSeconds }
            };
            var header = new Dictionary<string, object>
            {
                { "alg", "RS256" },
                { "typ", "JWT" },
                { "kid", Kid }
            };
            var signingInput = Base64Url.Encode(Encoding.UTF8.GetBytes(Serializer.Serialize(header))) +
                               "." +
                               Base64Url.Encode(Encoding.UTF8.GetBytes(Serializer.Serialize(claims)));
            var signature = serverKey.SignData(Encoding.UTF8.GetBytes(signingInput), "SHA256");
            return signingInput + "." + Base64Url.Encode(signature);
        }

        private static bool ContainsAscii(byte[] bytes, string text)
        {
            var needle = Encoding.UTF8.GetBytes(text);
            for (var index = 0; index + needle.Length <= bytes.Length; index++)
            {
                var matched = true;
                for (var offset = 0; offset < needle.Length; offset++)
                {
                    if (bytes[index + offset] != needle[offset])
                    {
                        matched = false;
                        break;
                    }
                }
                if (matched)
                {
                    return true;
                }
            }
            return false;
        }

        private static void Check(string name, bool condition, string detail)
        {
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name + ": " + detail);
            if (!condition)
            {
                Failures.Add(name + ": " + detail);
            }
        }
    }
}
