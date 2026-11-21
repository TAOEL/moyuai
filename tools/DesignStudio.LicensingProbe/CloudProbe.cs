using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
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
            var licenseKeyId = Require(config, "licenseKeyId");
            var licensePublicKeyPem = Require(config, "licensePublicKeyPem");
            var verifier = new LicenseTokenVerifier(new Dictionary<string, string>
            {
                { licenseKeyId, licensePublicKeyPem }
            });
            var deviceKeys = new DeviceKeyStore(Path.Combine(root, "device-key.dat"));
            var sessionPath = Path.Combine(root, "session.dat");
            var service = new CloudLicenseService(
                baseUrl,
                productId,
                "0.1.0-c3probe",
                deviceKeys,
                new CloudSessionStore(sessionPath),
                Environment.MachineName + " / C3 Probe",
                verifier);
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

            var online = service.EnsureOnlineAccess("core.app");
            Check("online access core.app", online != null && string.Equals(online.Status, "active", StringComparison.Ordinal),
                online == null ? "null" : online.Status + "/epoch=" + online.RevocationEpoch);
            var denied = false;
            try
            {
                service.EnsureOnlineAccess("cloud.ai");
            }
            catch (CloudApiException error)
            {
                denied = string.Equals(error.Code, "ENTITLEMENT_REQUIRED", StringComparison.Ordinal);
                Check("online rejects cloud.ai", denied, error.Code + "/" + error.Message);
            }
            if (!denied)
            {
                Check("online rejects cloud.ai", false, "request unexpectedly succeeded");
            }

            VerifyTokenChecks(verifier, service, productId, device.DeviceId);
            PolicyChecks();
            TrustMissingCheck(baseUrl, productId, deviceKeys, sessionPath);

            var offlineResponse = PostOfflineGrant(baseUrl, service.State.AccessToken, productId, device.DeviceId);
            Check("offline endpoint retired",
                offlineResponse.StatusCode == 410 &&
                offlineResponse.Body.IndexOf("OFFLINE_DISABLED", StringComparison.Ordinal) >= 0,
                offlineResponse.StatusCode + "/" + offlineResponse.Code);

            var legacyPath = Path.Combine(root, "offline-grant.dat");
            Check("no local offline grant file", !File.Exists(legacyPath), legacyPath);

            var reloaded = new CloudSessionStore(sessionPath).Load();
            Check("session DPAPI reload",
                reloaded != null && reloaded.HasAccessToken && reloaded.HasLicense,
                reloaded == null ? "null" : reloaded.LicenseId);
            var sessionBytes = File.ReadAllBytes(sessionPath);
            Check("session DPAPI at rest",
                !ContainsAscii(sessionBytes, reloaded.AccessToken) &&
                !ContainsAscii(sessionBytes, reloaded.RefreshToken) &&
                !ContainsAscii(sessionBytes, reloaded.LicenseToken),
                "token plaintext absent");

            var view = service.GetStatus();
            Check("status view", view.LoggedIn && view.DeviceRegistered && view.LicenseActive,
                "entitlements=" + (view.Entitlements == null ? 0 : view.Entitlements.Count));

            var unreachable = new CloudLicenseService(
                "http://127.0.0.1:1",
                productId,
                "0.1.0-c3probe",
                deviceKeys,
                new CloudSessionStore(sessionPath),
                Environment.MachineName + " / C3 Probe",
                verifier);
            var offlineDenied = false;
            try
            {
                unreachable.EnsureOnlineAccess("core.app");
            }
            catch (CloudApiException error)
            {
                offlineDenied = string.Equals(error.Code, "CLOUD_UNAVAILABLE", StringComparison.Ordinal);
                Check("offline access denied", offlineDenied, error.Code + "/" + error.Message);
            }
            if (!offlineDenied)
            {
                Check("offline access denied", false, "offline request unexpectedly succeeded");
            }
            var offlineView = unreachable.GetStatus();
            Check("offline state revoked", !offlineView.LicenseActive,
                "active=" + offlineView.LicenseActive + "/entitlements=" +
                (offlineView.Entitlements == null ? 0 : offlineView.Entitlements.Count));

            var summary = new Dictionary<string, object>
            {
                { "email", view.Email },
                { "deviceId", view.DeviceId },
                { "licenseId", view.LicenseId },
                { "revocationEpoch", view.RevocationEpoch },
                { "entitlements", EntitlementKeys(view.Entitlements) },
                { "offlineEndpointStatus", offlineResponse.StatusCode },
                { "offlineDenialCode", "CLOUD_UNAVAILABLE" },
                { "licenseKeyId", licenseKeyId },
                { "policyHardCap", EntitlementPolicy.MaxObjectsHardCap }
            };
            Console.WriteLine("CLOUD_PROBE_SUMMARY " + CloudJson.Serialize(summary));
        }

        // C3-B: the real issued LicenseToken must verify against the deployed
        // public key; tampered tokens, wrong epochs and wrong devices must not.
        private static void VerifyTokenChecks(
            LicenseTokenVerifier verifier, CloudLicenseService service, string productId, string deviceId)
        {
            var token = service.State.LicenseToken;
            var epoch = service.State.RevocationEpoch;
            var verified = true;
            var detail = "kid trusted, RS256 + claims ok";
            try
            {
                verifier.Verify(token, productId, deviceId, epoch);
            }
            catch (CloudApiException error)
            {
                verified = false;
                detail = error.Code + "/" + error.Message;
            }
            Check("license token verifies", verified, detail);

            var parts = token.Split('.');
            var claims = CloudJson.ParseObject(Encoding.UTF8.GetString(Base64UrlDecode(parts[1])));
            claims["productId"] = "prod_tampered";
            var tampered = parts[0] + "." +
                           Base64UrlEncode(Encoding.UTF8.GetBytes(CloudJson.Serialize(claims))) + "." + parts[2];
            ExpectTokenInvalid("tampered token rejected", delegate { verifier.Verify(tampered, productId, deviceId, epoch); });
            ExpectTokenInvalid("wrong epoch rejected", delegate { verifier.Verify(token, productId, deviceId, epoch + 1); });
            ExpectTokenInvalid("wrong device rejected", delegate { verifier.Verify(token, productId, deviceId + "-other", epoch); });
        }

        private static void ExpectTokenInvalid(string name, Action action)
        {
            try
            {
                action();
                Check(name, false, "unexpectedly accepted");
            }
            catch (CloudApiException error)
            {
                Check(name,
                    string.Equals(error.Code, "LICENSE_TOKEN_INVALID", StringComparison.Ordinal),
                    error.Code + "/" + error.Message);
            }
        }

        // C3-B: synthetic entitlement lists prove the generated policy mirror
        // enforces host binding, per-command requires and the batch hard cap.
        private static void PolicyChecks()
        {
            var full = new List<CloudEntitlement>
            {
                new CloudEntitlement { Key = "core.app", Value = true },
                new CloudEntitlement { Key = "host.bridge", Value = true },
                new CloudEntitlement { Key = "host.cdr", Value = true },
                new CloudEntitlement { Key = "max.objects", Value = 1000 },
                new CloudEntitlement { Key = "unknown.key", Value = true }
            };
            Check("policy full grant passes",
                EntitlementPolicy.MissingEntitlements(full, "text.replaceFont").Count == 0,
                "text.replaceFont; unknown keys ignored");
            Check("policy hard cap 200",
                EntitlementPolicy.EffectiveObjectLimit(full) == EntitlementPolicy.MaxObjectsHardCap,
                "min(1000,200)=200");

            var noCdr = new List<CloudEntitlement>(full);
            noCdr.RemoveAll(delegate(CloudEntitlement e) { return e.Key == "host.cdr"; });
            var missing = EntitlementPolicy.MissingEntitlements(noCdr, "host.getSnapshot");
            Check("policy missing host.cdr denied",
                missing.Count == 1 && missing[0] == "host.cdr",
                string.Join(",", missing));

            var falseApp = new List<CloudEntitlement>(full);
            falseApp.RemoveAll(delegate(CloudEntitlement e) { return e.Key == "core.app"; });
            falseApp.Add(new CloudEntitlement { Key = "core.app", Value = false });
            Check("policy false core.app denied",
                EntitlementPolicy.MissingEntitlements(falseApp, "font.list").Contains("core.app"),
                "core.app=false is not a grant");

            var small = new List<CloudEntitlement>(full);
            small.RemoveAll(delegate(CloudEntitlement e) { return e.Key == "max.objects"; });
            small.Add(new CloudEntitlement { Key = "max.objects", Value = 50 });
            Check("policy entitlement cap 50",
                EntitlementPolicy.EffectiveObjectLimit(small) == 50,
                "min(50,200)=50");

            var noMax = new List<CloudEntitlement>(full);
            noMax.RemoveAll(delegate(CloudEntitlement e) { return e.Key == "max.objects"; });
            Check("policy missing max.objects zero",
                EntitlementPolicy.EffectiveObjectLimit(noMax) == 0,
                "missing entitlement denies batches");

            Check("policy unknown command denied",
                EntitlementPolicy.MissingEntitlements(full, "system.execute").Count > 0,
                "COMMAND_NOT_ALLOWED marker");
            Check("policy text commands object-limited",
                EntitlementPolicy.IsObjectLimited("text.list") &&
                EntitlementPolicy.IsObjectLimited("text.replaceFont") &&
                EntitlementPolicy.IsObjectLimited("text.fitSize") &&
                EntitlementPolicy.IsObjectLimited("text.setFillColor") &&
                !EntitlementPolicy.IsObjectLimited("font.list"),
                "text.* limited, font.list not");
        }

        // C3-B: a build without the read-only trust file must fail closed even
        // when the online status says active.
        private static void TrustMissingCheck(
            string baseUrl, string productId, DeviceKeyStore deviceKeys, string sessionPath)
        {
            var untrusted = new CloudLicenseService(
                baseUrl,
                productId,
                "0.1.0-c3probe",
                deviceKeys,
                new CloudSessionStore(sessionPath),
                Environment.MachineName + " / C3 Probe",
                new LicenseTokenVerifier(null));
            var denied = false;
            try
            {
                untrusted.EnsureOnlineAccess("core.app");
            }
            catch (CloudApiException error)
            {
                denied = string.Equals(error.Code, "LICENSE_TRUST_MISSING", StringComparison.Ordinal);
                Check("trust missing denied", denied, error.Code + "/" + error.Message);
            }
            if (!denied)
            {
                Check("trust missing denied", false, "request unexpectedly succeeded");
            }
            Check("trust missing clears state", !untrusted.GetStatus().LicenseActive,
                "active=false, entitlements cleared");
        }

        private static string Base64UrlEncode(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static byte[] Base64UrlDecode(string value)
        {
            var text = value.Replace('-', '+').Replace('_', '/');
            switch (text.Length % 4)
            {
                case 2:
                    text += "==";
                    break;
                case 3:
                    text += "=";
                    break;
            }
            return Convert.FromBase64String(text);
        }

        private static PostResult PostOfflineGrant(string baseUrl, string token, string productId, string deviceId)
        {
            var request = (HttpWebRequest)WebRequest.Create(baseUrl.TrimEnd('/') + "/licenses/offline-grant");
            request.Method = "POST";
            request.Accept = "application/json";
            request.UserAgent = "DESIGNSTUDIO-CDR/0.1.0";
            request.Headers["Authorization"] = "Bearer " + token;
            request.Headers["Idempotency-Key"] = "probe-" + Guid.NewGuid().ToString("N");
            request.Headers["X-Correlation-Id"] = "probe-" + Guid.NewGuid().ToString("N");
            var body = new JavaScriptSerializer().Serialize(new Dictionary<string, object>
            {
                { "productId", productId },
                { "deviceId", deviceId }
            });
            var payload = Encoding.UTF8.GetBytes(body);
            request.ContentType = "application/json; charset=utf-8";
            request.ContentLength = payload.Length;
            using (var stream = request.GetRequestStream())
            {
                stream.Write(payload, 0, payload.Length);
            }
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    using (var stream = response.GetResponseStream())
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        var text = reader.ReadToEnd();
                        return new PostResult((int)response.StatusCode, ExtractCode(text), text);
                    }
                }
            }
            catch (WebException exception)
            {
                var response = exception.Response as HttpWebResponse;
                if (response == null)
                {
                    return new PostResult(0, "NETWORK_ERROR", exception.Message);
                }
                using (response)
                using (var stream = response.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    var text = reader.ReadToEnd();
                    return new PostResult((int)response.StatusCode, ExtractCode(text), text);
                }
            }
        }

        private static string ExtractCode(string text)
        {
            try
            {
                var document = CloudJson.ParseObject(text);
                var error = CloudJson.GetObject(document, "error");
                return error == null ? null : CloudJson.GetString(error, "code");
            }
            catch (Exception)
            {
                return null;
            }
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
                if (matched) return true;
            }
            return false;
        }

        private static void Check(string name, bool condition, string detail)
        {
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name + ": " + detail);
            if (!condition) Failures.Add(name + ": " + detail);
        }

        private sealed class PostResult
        {
            public PostResult(int statusCode, string code, string body)
            {
                StatusCode = statusCode;
                Code = code;
                Body = body;
            }

            public int StatusCode { get; private set; }
            public string Code { get; private set; }
            public string Body { get; private set; }
        }
    }
}
