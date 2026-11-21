using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using DesignStudio.Cdr2024.Licensing;

namespace DesignStudio.Cdr2024.Cloud
{
    // Owns the local Cloud session and the device/license lifecycle. It keeps
    // tokens out of the WebView and is safe to call from a background worker.
    public sealed class CloudLicenseService
    {
        public const string DefaultProductId = "prod_designstudio";

        private readonly CloudApiClient _api;
        private readonly CloudSessionStore _sessionStore;
        private readonly DeviceKeyStore _deviceKeys;
        private readonly OfflineGrantVerifier _offlineVerifier;
        private readonly OfflineLicenseStore _offlineStore;
        private readonly string _productId;
        private readonly string _appVersion;
        private readonly string _deviceName;
        private CloudSessionState _state;

        public CloudLicenseService(
            string baseUrl,
            string productId,
            string appVersion,
            DeviceKeyStore deviceKeys = null,
            CloudSessionStore sessionStore = null,
            OfflineGrantVerifier offlineVerifier = null,
            OfflineLicenseStore offlineStore = null,
            string deviceName = null)
        {
            if (string.IsNullOrEmpty(productId)) throw new ArgumentException("productId is required", "productId");
            _api = new CloudApiClient(baseUrl);
            _productId = productId;
            _appVersion = string.IsNullOrEmpty(appVersion) ? "0.1.0" : appVersion;
            _deviceName = string.IsNullOrEmpty(deviceName)
                ? (Environment.MachineName + " / CorelDRAW")
                : deviceName;
            _deviceKeys = deviceKeys ?? new DeviceKeyStore();
            _sessionStore = sessionStore ?? new CloudSessionStore();
            _offlineVerifier = offlineVerifier;
            _offlineStore = offlineStore ?? new OfflineLicenseStore();
            _state = _sessionStore.Load();
        }

        public string BaseUrl
        {
            get { return _api.BaseUrl; }
        }

        public string ProductId
        {
            get { return _productId; }
        }

        public CloudSessionState State
        {
            get { return _state; }
        }

        public bool HasSession
        {
            get { return _state != null && _state.HasAccessToken; }
        }

        public CloudAuthResult Login(string email, string password)
        {
            var auth = _api.Login(email, password);
            var previous = _state;
            _state = new CloudSessionState
            {
                ServerUrl = _api.BaseUrl,
                UserId = auth.UserId,
                Email = auth.Email,
                DisplayName = auth.DisplayName,
                AccessToken = auth.AccessToken,
                RefreshToken = auth.RefreshToken,
                AccessExpiresAt = DateTime.UtcNow.AddSeconds(auth.ExpiresIn),
                RefreshExpiresAt = DateTime.UtcNow.AddSeconds(auth.RefreshExpiresIn),
                DeviceId = previous != null && string.Equals(previous.UserId, auth.UserId, StringComparison.Ordinal)
                    ? previous.DeviceId
                    : null,
                DeviceName = previous != null && string.Equals(previous.UserId, auth.UserId, StringComparison.Ordinal)
                    ? previous.DeviceName
                    : null,
                Entitlements = new List<CloudEntitlement>(),
                UpdatedAt = DateTime.UtcNow
            };
            _sessionStore.Save(_state);
            return auth;
        }

        public CloudDeviceInfo EnsureDevice()
        {
            RequireSession();
            EnsureFreshAccessToken();
            var installId = BuildInstallId();
            var device = _api.RegisterDevice(
                _state.AccessToken,
                installId,
                _deviceName,
                _appVersion,
                _deviceKeys.PublicKeyBase64());
            _state.DeviceId = device.DeviceId;
            _state.DeviceName = device.DeviceName;
            _state.LastError = null;
            _sessionStore.Save(_state);
            return device;
        }

        public CloudLicenseInfo ActivateWithCode(string activationCode)
        {
            if (string.IsNullOrWhiteSpace(activationCode))
            {
                throw new ArgumentException("activationCode is required", "activationCode");
            }
            RequireSession();
            EnsureFreshAccessToken();
            EnsureDeviceRegistered();
            var challenge = _api.Challenge(_state.AccessToken, _state.DeviceId, "license.activate");
            var canonical = string.Join(
                "\n",
                "DESIGNSTUDIO-DEVICE-PROOF-V1",
                "license.activate",
                challenge.ChallengeId,
                challenge.Nonce,
                _state.DeviceId,
                _productId,
                Sha256Hex(activationCode));
            var signature = _deviceKeys.SignCanonical(canonical);
            var license = _api.Activate(
                _state.AccessToken,
                _productId,
                _state.DeviceId,
                challenge.ChallengeId,
                signature,
                "activationCode",
                activationCode);
            ApplyLicense(license);
            return license;
        }

        public CloudLicenseInfo RefreshLicense()
        {
            RequireLicense();
            EnsureFreshAccessToken();
            var challenge = _api.Challenge(_state.AccessToken, _state.DeviceId, "license.refresh");
            var jti = ReadJwtJti(_state.LicenseToken);
            if (string.IsNullOrEmpty(jti))
            {
                throw new CloudApiException("INVALID_LICENSE_TOKEN", "LicenseToken has no jti claim", 0, null);
            }
            var canonical = string.Join(
                "\n",
                "DESIGNSTUDIO-DEVICE-PROOF-V1",
                "license.refresh",
                challenge.ChallengeId,
                challenge.Nonce,
                _state.DeviceId,
                _productId,
                jti);
            var signature = _deviceKeys.SignCanonical(canonical);
            var license = _api.RefreshLicense(
                _state.AccessToken,
                _productId,
                _state.DeviceId,
                challenge.ChallengeId,
                signature,
                _state.LicenseToken);
            ApplyLicense(license);
            return license;
        }

        public CloudOfflineGrantInfo IssueOfflineGrant()
        {
            RequireLicense();
            if (_offlineVerifier == null)
            {
                throw new CloudApiException(
                    "OFFLINE_KEY_UNTRUSTED",
                    "No trusted offline public key is configured",
                    0,
                    null);
            }
            EnsureFreshAccessToken();
            var grant = _api.IssueOfflineGrant(_state.AccessToken, _productId, _state.DeviceId);
            var manager = CreateOfflineManager();
            var verification = manager.InstallGrant(grant.OfflineGrant, DateTime.UtcNow);
            if (!verification.IsValid)
            {
                throw new CloudApiException(
                    verification.Code,
                    verification.Message,
                    0,
                    grant.CorrelationId);
            }
            _state.LastError = null;
            _state.LastSyncAt = DateTime.UtcNow;
            _sessionStore.Save(_state);
            return grant;
        }

        public CloudLicenseStatus SyncStatus()
        {
            RequireSession();
            if (!_state.HasDevice)
            {
                throw new CloudApiException("DEVICE_NOT_REGISTERED", "Register a device before syncing", 0, null);
            }
            EnsureFreshAccessToken();
            var status = _api.Status(_state.AccessToken, _productId, _state.DeviceId);
            if (status != null)
            {
                _state.LicenseId = status.LicenseId;
                _state.RevocationEpoch = status.RevocationEpoch;
                _state.OfflineGraceSeconds = status.OfflineGraceSeconds;
                _state.Entitlements = status.Entitlements ?? new List<CloudEntitlement>();
                _state.LastSyncAt = DateTime.UtcNow;
                _state.LastError = null;
                if (!string.Equals(status.Status, "active", StringComparison.Ordinal))
                {
                    _state.Entitlements = new List<CloudEntitlement>();
                    ClearOfflineGrant();
                }
                else if (_state.HasLicense && _offlineVerifier != null)
                {
                    var manager = CreateOfflineManager();
                    manager.ApplyOnlineSnapshot(new OnlineLicenseSnapshot
                    {
                        LicenseId = status.LicenseId,
                        ProductId = _productId,
                        RevocationEpoch = status.RevocationEpoch,
                        LicenseActive = true
                    }, DateTime.UtcNow);
                }
                _sessionStore.Save(_state);
            }
            return status;
        }

        public OfflineLicenseEvaluation EvaluateOffline(string entitlementKey)
        {
            if (!_state.HasDevice) return OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.NoGrant, "NO_DEVICE");
            var manager = CreateOfflineManager();
            return manager.Evaluate(entitlementKey, DateTime.UtcNow);
        }

        public CloudStatusView GetStatus()
        {
            return new CloudStatusView
            {
                LoggedIn = _state != null && _state.HasAccessToken,
                DeviceRegistered = _state != null && _state.HasDevice,
                LicenseActive = _state != null && _state.HasLicense && _state.Entitlements != null &&
                                _state.Entitlements.Count > 0,
                Email = _state == null ? null : _state.Email,
                DeviceId = _state == null ? null : _state.DeviceId,
                LicenseId = _state == null ? null : _state.LicenseId,
                LicenseExpiresAt = _state == null ? null : _state.LicenseExpiresAt,
                RevocationEpoch = _state == null ? 0 : _state.RevocationEpoch,
                Entitlements = _state == null ? new List<CloudEntitlement>() : _state.Entitlements,
                LastError = _state == null ? null : _state.LastError,
                LastSyncAt = _state == null ? null : _state.LastSyncAt
            };
        }

        public void Logout()
        {
            if (_state != null && _state.HasAccessToken)
            {
                try
                {
                    _api.Logout(_state.AccessToken);
                }
                catch (CloudApiException)
                {
                    // Local logout must still clear credentials if the server is unreachable.
                }
            }
            _state = null;
            _sessionStore.Clear();
            ClearOfflineGrant();
        }

        public void ClearLocalSession()
        {
            _state = null;
            _sessionStore.Clear();
            ClearOfflineGrant();
        }

        private void RequireSession()
        {
            if (_state == null || !_state.HasAccessToken)
            {
                throw new CloudApiException("UNAUTHORIZED", "Cloud login is required", 401, null);
            }
        }

        private void RequireLicense()
        {
            RequireSession();
            if (!_state.HasLicense)
            {
                throw new CloudApiException("LICENSE_NOT_FOUND", "Activate a license first", 0, null);
            }
        }

        private void EnsureDeviceRegistered()
        {
            if (!_state.HasDevice)
            {
                EnsureDevice();
            }
        }

        private void EnsureFreshAccessToken()
        {
            if (!_state.HasAccessToken) throw new CloudApiException("UNAUTHORIZED", "Cloud login is required", 401, null);
            if (_state.AccessExpiresAt.HasValue &&
                _state.AccessExpiresAt.Value > DateTime.UtcNow.AddSeconds(60))
            {
                return;
            }
            if (string.IsNullOrEmpty(_state.RefreshToken))
            {
                throw new CloudApiException("UNAUTHORIZED", "Cloud session expired; sign in again", 401, null);
            }
            var auth = _api.RefreshAccess(_state.RefreshToken);
            _state.AccessToken = auth.AccessToken;
            _state.RefreshToken = auth.RefreshToken;
            _state.AccessExpiresAt = DateTime.UtcNow.AddSeconds(auth.ExpiresIn);
            _state.RefreshExpiresAt = DateTime.UtcNow.AddSeconds(auth.RefreshExpiresIn);
            _sessionStore.Save(_state);
        }

        private void ApplyLicense(CloudLicenseInfo license)
        {
            if (license == null) throw new ArgumentNullException("license");
            _state.LicenseId = license.LicenseId;
            _state.LicenseToken = license.LicenseToken;
            _state.LicenseExpiresAt = null;
            _state.RevocationEpoch = license.RevocationEpoch;
            _state.OfflineGraceSeconds = license.OfflineGraceSeconds;
            _state.Entitlements = license.Entitlements ?? new List<CloudEntitlement>();
            _state.LastError = null;
            _state.LastSyncAt = DateTime.UtcNow;
            _sessionStore.Save(_state);
        }

        private OfflineLicenseManager CreateOfflineManager()
        {
            return new OfflineLicenseManager(
                _offlineVerifier,
                _offlineStore,
                _deviceKeys,
                _productId,
                _state.DeviceId,
                60,
                () => DateTime.UtcNow);
        }

        private void ClearOfflineGrant()
        {
            _offlineStore.Clear();
        }

        private string BuildInstallId()
        {
            var fingerprint = _deviceKeys.Fingerprint();
            return "install_" + fingerprint.Substring(0, 24);
        }

        private static string Sha256Hex(string value)
        {
            using (var sha = SHA256.Create())
            {
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value)))
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
            }
        }

        private static string ReadJwtJti(string token)
        {
            if (string.IsNullOrEmpty(token)) return null;
            var parts = token.Split('.');
            if (parts.Length != 3) return null;
            try
            {
                var payload = Base64Url.Decode(parts[1]);
                var document = CloudJson.ParseObject(Encoding.UTF8.GetString(payload));
                return CloudJson.GetString(document, "jti");
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
