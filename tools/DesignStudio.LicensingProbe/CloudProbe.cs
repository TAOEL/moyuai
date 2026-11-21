using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using DesignStudio.Cdr2024.Cloud;
using DesignStudio.Cdr2024.Licensing;

namespace DesignStudio.LicensingProbe
{
    // C3-A network probe. It exercises the real local Cloud API with a real
    // device key and a real activation code. Configuration contains secrets and
    // must live outside the repository.
    internal static class CloudProbe
    {
        private static readonly List<string> Failures = new List<string>();

        public static int Run(string configPath)
        {
            if (!File.Exists(configPath))
            {
                Console.WriteLine("FAIL cloud-config-not-found: " + configPath);
                return 1;
            }
            var config = CloudJson.ParseObject(File.ReadAllText(configPath));
            var root = Path.Combine(Path.GetTempPath(), "ds-cloud-probe-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(root);
                Execute(config, root);
            }
            catch (Exception exception)
            {
                Console.WriteLine("FAIL cloud-probe-exception: " + exception.GetType().FullName + ": " + exception.Message);
                if (exception is CloudApiException)
                {
                    var cloud = (CloudApiException)exception;
                    Console.WriteLine("FAIL cloud-probe-code: " + cloud.Code + "/" + cloud.StatusCode + "/" + cloud.CorrelationId);
                }
                Failures.Add("cloud-probe-exception: " + exception.Message);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(root)) Directory.Delete(root, true);
                }
                catch (IOException)
                {
                    // OS may still hold a handle; temporary data is harmless.
                }
            }

            if (Failures.Count > 0)
            {
                Console.WriteLine("FAIL");
                foreach (var failure in Failures) Console.WriteLine("- " + failure);
                return 1;
            }
            Console.WriteLine("PASS");
            return 0;
        }

        private static void Execute(IDictionary<string, object> config, string root)
        {
            var baseUrl = Require(config, "baseUrl");
            var email = Require(config, "email");
            var password = Require(config, "password");
            var activationCode = Require(config, "activationCode");
            var productId = CloudJson.GetString(config, "productId") ?? CloudLicenseService.DefaultProductId;
            var offlineKeyId = Require(config, "offlineKeyId");
            var offlinePublicPem = Require(config, "offlinePublicKeyPem");
            var deviceKeys = new DeviceKeyStore(Path.Combine(root, "device-key.dat"));
            var verifier = new OfflineGrantVerifier(
                new Dictionary<string, string> { { offlineKeyId, offlinePublicPem } },
                60,
                604800);
            var service = new CloudLicenseService(
                baseUrl,
                productId,
                "0.1.0-c3probe",
                deviceKeys,
                new CloudSessionStore(Path.Combine(root, "session.dat")),
                verifier,
                new OfflineLicenseStore(Path.Combine(root, "offline-grant.dat")),
                Environment.MachineName + " / C3 Probe");
            Check("device fingerprint", deviceKeys.Fingerprint().Length == 64, deviceKeys.Fingerprint());

            var auth = service.Login(email, password);
            Check("auth login", !string.IsNullOrEmpty(auth.AccessToken) && auth.EmailVerified,
                auth.CorrelationId + "/verified=" + auth.EmailVerified);

            var device = service.EnsureDevice();
            Check("device register", !string.IsNullOrEmpty(device.DeviceId), device.DeviceId);

            var license = service.ActivateWithCode(activationCode);
            Check("license activate", !string.IsNullOrEmpty(license.LicenseId) &&
                                      !string.IsNullOrEmpty(license.LicenseToken),
                license.LicenseId + "/status=" + license.Status);
            Check("license entitlements", license.Entitlements != null && license.Entitlements.Count >= 4,
                "count=" + (license.Entitlements == null ? 0 : license.Entitlements.Count));

            var status = service.SyncStatus();
            Check("license status", status != null && string.Equals(status.Status, "active", StringComparison.Ordinal),
                status == null ? "null" : status.Status + "/epoch=" + status.RevocationEpoch);

            var refreshed = service.RefreshLicense();
            Check("license refresh", refreshed != null && !string.IsNullOrEmpty(refreshed.LicenseToken) &&
                                     !string.Equals(refreshed.LicenseToken, license.LicenseToken, StringComparison.Ordinal),
                refreshed == null ? "null" : "rotated");

            var grant = service.IssueOfflineGrant();
            Check("offline grant", grant != null && !string.IsNullOrEmpty(grant.OfflineGrant),
                grant == null ? "null" : grant.GrantId + "/kid=" + grant.OfflineKeyId);
            Check("offline grant allowlist",
                HasExactEntitlements(grant.Entitlements,
                    new[] { "core.app", "host.bridge", "host.cdr", "max.objects" }),
                string.Join(",", EntitlementKeys(grant.Entitlements)));
            var offline = service.EvaluateOffline("core.app");
            Check("offline evaluate core.app", offline.Status == OfflineLicenseStatus.Active,
                offline.Status + "/" + offline.Code);
            var onlineOnly = service.EvaluateOffline("cloud.ai");
            Check("offline rejects cloud.ai", onlineOnly.Status == OfflineLicenseStatus.EntitlementMissing,
                onlineOnly.Status + "/" + onlineOnly.Code);

            var reloaded = new CloudSessionStore(Path.Combine(root, "session.dat")).Load();
            Check("session DPAPI reload",
                reloaded != null && reloaded.HasAccessToken && reloaded.HasLicense,
                reloaded == null ? "null" : reloaded.LicenseId);
            var sessionBytes = File.ReadAllBytes(Path.Combine(root, "session.dat"));
            Check("session DPAPI at rest",
                !ContainsAscii(sessionBytes, reloaded.AccessToken) &&
                !ContainsAscii(sessionBytes, reloaded.RefreshToken) &&
                !ContainsAscii(sessionBytes, reloaded.LicenseToken),
                "token plaintext absent");
            var offlineBytes = File.ReadAllBytes(Path.Combine(root, "offline-grant.dat"));
            Check("offline grant DPAPI at rest",
                !ContainsAscii(offlineBytes, grant.OfflineGrant),
                "plaintext grant absent");

            var view = service.GetStatus();
            Check("status view", view.LoggedIn && view.DeviceRegistered && view.LicenseActive,
                "entitlements=" + (view.Entitlements == null ? 0 : view.Entitlements.Count));
            var summary = new Dictionary<string, object>
            {
                { "email", view.Email },
                { "deviceId", view.DeviceId },
                { "licenseId", view.LicenseId },
                { "revocationEpoch", view.RevocationEpoch },
                { "entitlements", EntitlementKeys(view.Entitlements) },
                { "grantId", grant.GrantId },
                { "offlineUntil", grant.OfflineUntil.HasValue ? grant.OfflineUntil.Value.ToString("o") : null }
            };
            Console.WriteLine("CLOUD_PROBE_SUMMARY " + CloudJson.Serialize(summary));
        }

        private static string Require(IDictionary<string, object> config, string key)
        {
            var value = CloudJson.GetString(config, key);
            if (string.IsNullOrEmpty(value)) throw new ArgumentException("Probe config missing " + key);
            return value;
        }

        private static List<string> EntitlementKeys(IList<CloudEntitlement> entitlements)
        {
            var keys = new List<string>();
            if (entitlements == null) return keys;
            foreach (var item in entitlements)
            {
                if (!string.IsNullOrEmpty(item.Key)) keys.Add(item.Key);
            }
            return keys;
        }

        private static bool HasExactEntitlements(IList<CloudEntitlement> entitlements, string[] expected)
        {
            var keys = EntitlementKeys(entitlements);
            if (keys.Count != expected.Length) return false;
            foreach (var key in expected)
            {
                if (!keys.Contains(key)) return false;
            }
            return true;
        }

        private static bool ContainsAscii(byte[] bytes, string text)
        {
            var needle = System.Text.Encoding.UTF8.GetBytes(text);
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
                if (matched) return true;
            }
            return false;
        }

        private static void Check(string name, bool condition, string detail)
        {
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name + ": " + detail);
            if (!condition) Failures.Add(name + ": " + detail);
        }
    }
}
