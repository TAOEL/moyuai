using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace DesignStudio.Cdr2024.Licensing
{
    // Coordinates offline grant validation, state persistence, clock rollback and online revocation sync.
    // It never mutates the document and always degrades to a denied evaluation rather than throwing at callers.
    public sealed class OfflineLicenseManager
    {
        private readonly OfflineGrantVerifier _verifier;
        private readonly OfflineLicenseStore _store;
        private readonly DeviceKeyStore _deviceKeys;
        private readonly string _productId;
        private readonly string _deviceId;
        private readonly int _clockRollbackToleranceSeconds;
        private readonly Func<DateTime> _clock;

        public OfflineLicenseManager(
            OfflineGrantVerifier verifier,
            OfflineLicenseStore store,
            DeviceKeyStore deviceKeys,
            string productId,
            string deviceId,
            int clockRollbackToleranceSeconds = 60,
            Func<DateTime> clock = null)
        {
            if (verifier == null) throw new ArgumentNullException("verifier");
            if (store == null) throw new ArgumentNullException("store");
            if (deviceKeys == null) throw new ArgumentNullException("deviceKeys");
            if (string.IsNullOrEmpty(productId)) throw new ArgumentException("productId is required", "productId");
            if (string.IsNullOrEmpty(deviceId)) throw new ArgumentException("deviceId is required", "deviceId");
            _verifier = verifier;
            _store = store;
            _deviceKeys = deviceKeys;
            _productId = productId;
            _deviceId = deviceId;
            _clockRollbackToleranceSeconds = Math.Max(0, clockRollbackToleranceSeconds);
            _clock = clock ?? (() => DateTime.UtcNow);
        }

        public OfflineGrantVerification InstallGrant(string offlineGrantToken, DateTime? utcNow = null)
        {
            var now = Normalize(utcNow);
            if (!VerifyDevicePossession(offlineGrantToken))
            {
                return OfflineGrantVerification.Invalid(
                    "DEVICE_PROOF_INVALID",
                    "The device private key could not prove possession of the registered key");
            }
            var verification = _verifier.Verify(
                offlineGrantToken,
                new OfflineGrantExpectation
                {
                    ProductId = _productId,
                    DeviceId = _deviceId,
                    DeviceKeyFingerprint = _deviceKeys.Fingerprint()
                },
                now);
            if (!verification.IsValid)
            {
                return verification;
            }
            var existing = _store.Load();
            if (existing != null &&
                string.Equals(existing.LicenseId, verification.Claims.LicenseId, StringComparison.Ordinal) &&
                verification.Claims.RevocationEpoch < existing.RevocationEpoch)
            {
                return OfflineGrantVerification.Invalid(
                    "REVOCATION_EPOCH_REGRESSION",
                    "OfflineGrant revocation epoch is older than the locally observed epoch");
            }
            var state = new OfflineLicenseState
            {
                GrantToken = offlineGrantToken,
                GrantId = verification.Claims.Jti,
                LicenseId = verification.Claims.LicenseId,
                ProductId = verification.Claims.ProductId,
                DeviceId = verification.Claims.DeviceId,
                DeviceKeyFingerprint = verification.Claims.DeviceKeyFingerprint,
                OfflineUntil = verification.Claims.OfflineUntil,
                LicenseExpiresAt = verification.Claims.LicenseExpiresAt,
                RevocationEpoch = verification.Claims.RevocationEpoch,
                LastObservedClockUtcTicks = now.Ticks,
                SavedAtUtcTicks = now.Ticks,
                EntitlementKeys = EntitlementKeys(verification.Claims)
            };
            _store.Save(state);
            return verification;
        }

        public string CurrentDeviceId
        {
            get { return _deviceId; }
        }

        public OfflineLicenseEvaluation Evaluate(string requiredEntitlement = null, DateTime? utcNow = null)
        {
            try
            {
                var now = Normalize(utcNow);
                var state = _store.Load();
                if (state == null)
                {
                    return OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.NoGrant, "NO_GRANT");
                }
                if (!string.Equals(state.ProductId, _productId, StringComparison.Ordinal))
                {
                    return OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.GrantInvalid, "PRODUCT_MISMATCH");
                }
                if (!string.Equals(state.DeviceId, _deviceId, StringComparison.Ordinal))
                {
                    return OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.DeviceMismatch, "DEVICE_ID_MISMATCH");
                }
                if (!string.Equals(state.DeviceKeyFingerprint, _deviceKeys.Fingerprint(), StringComparison.OrdinalIgnoreCase))
                {
                    return OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.DeviceMismatch, "DEVICE_KEY_MISMATCH");
                }
                if (now.Ticks + TimeSpan.FromSeconds(_clockRollbackToleranceSeconds).Ticks <
                    state.LastObservedClockUtcTicks)
                {
                    return OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.ClockRollback, "CLOCK_ROLLBACK");
                }
                if (!VerifyDevicePossession(state.GrantToken))
                {
                    return OfflineLicenseEvaluation.Deny(
                        OfflineLicenseStatus.DeviceMismatch,
                        "DEVICE_PROOF_INVALID");
                }

                var verification = _verifier.Verify(
                    state.GrantToken,
                    new OfflineGrantExpectation
                    {
                        ProductId = _productId,
                        DeviceId = state.DeviceId,
                        DeviceKeyFingerprint = state.DeviceKeyFingerprint
                    },
                    now);
                if (!verification.IsValid)
                {
                    var status = verification.Code == "GRANT_EXPIRED"
                        ? OfflineLicenseStatus.Expired
                        : verification.Code == "GRANT_DEVICE_KEY"
                            ? OfflineLicenseStatus.DeviceMismatch
                            : OfflineLicenseStatus.GrantInvalid;
                    return OfflineLicenseEvaluation.Deny(status, verification.Code);
                }
                if (verification.Claims.OfflineUntil <= OfflineGrantVerifier.ToUnixSeconds(now))
                {
                    return OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.Expired, "GRANT_EXPIRED");
                }
                if (requiredEntitlement != null && !verification.Claims.HasEntitlement(requiredEntitlement))
                {
                    return OfflineLicenseEvaluation.Deny(
                        OfflineLicenseStatus.EntitlementMissing,
                        "ENTITLEMENT_NOT_OFFLINE");
                }

                if (now.Ticks > state.LastObservedClockUtcTicks)
                {
                    state.LastObservedClockUtcTicks = now.Ticks;
                    _store.Save(state);
                }
                return new OfflineLicenseEvaluation
                {
                    Status = OfflineLicenseStatus.Active,
                    Code = "OFFLINE_ACTIVE",
                    OfflineUntilUtcSeconds = verification.Claims.OfflineUntil,
                    EntitlementKeys = EntitlementKeys(verification.Claims)
                };
            }
            catch (Exception exception)
            {
                return OfflineLicenseEvaluation.Deny(
                    OfflineLicenseStatus.GrantInvalid,
                    "EVALUATION_FAILED:" + exception.GetType().Name);
            }
        }

        public OfflineLicenseEvaluation ApplyOnlineSnapshot(OnlineLicenseSnapshot snapshot, DateTime? utcNow = null)
        {
            try
            {
                if (snapshot == null)
                {
                    return OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.GrantInvalid, "SNAPSHOT_MISSING");
                }
                if (snapshot.Revoked || !snapshot.LicenseActive)
                {
                    _store.Clear();
                    return OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.Revoked, "LICENSE_REVOKED_ONLINE");
                }
                var state = _store.Load();
                if (state != null && !string.Equals(state.LicenseId, snapshot.LicenseId, StringComparison.Ordinal))
                {
                    _store.Clear();
                    return OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.Revoked, "LICENSE_CHANGED_ONLINE");
                }
                if (state != null && snapshot.RevocationEpoch > state.RevocationEpoch)
                {
                    _store.Clear();
                    return OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.Revoked, "REVOCATION_EPOCH_ADVANCED");
                }
                if (state != null && snapshot.RevocationEpoch < state.RevocationEpoch)
                {
                    // A lower epoch cannot restore rights. Ignore any token carried by a stale snapshot.
                    return Evaluate(null, utcNow);
                }
                if (!string.IsNullOrEmpty(snapshot.OfflineGrantToken))
                {
                    var installed = InstallGrant(snapshot.OfflineGrantToken, utcNow);
                    return installed.IsValid
                        ? Evaluate(null, utcNow)
                        : OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.GrantInvalid, installed.Code);
                }
                return state == null
                    ? OfflineLicenseEvaluation.Deny(OfflineLicenseStatus.NoGrant, "NO_GRANT")
                    : Evaluate(null, utcNow);
            }
            catch (Exception exception)
            {
                return OfflineLicenseEvaluation.Deny(
                    OfflineLicenseStatus.GrantInvalid,
                    "ONLINE_SYNC_FAILED:" + exception.GetType().Name);
            }
        }

        public void Clear()
        {
            _store.Clear();
        }

        private DateTime Normalize(DateTime? utcNow)
        {
            var value = utcNow.HasValue ? utcNow.Value : _clock();
            return value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
        }

        private static IList<string> EntitlementKeys(OfflineGrantClaimsView claims)
        {
            var keys = new List<string>();
            foreach (var item in claims.Entitlements)
            {
                keys.Add(item.Key);
            }
            return keys;
        }

        private bool VerifyDevicePossession(string grantToken)
        {
            try
            {
                using (var sha = SHA256.Create())
                {
                    var tokenHash = RsaPem.ToHex(sha.ComputeHash(Encoding.UTF8.GetBytes(grantToken)));
                    var canonical = "DESIGNSTUDIO-DEVICE-PROOF-V1\noffline-grant\n" + tokenHash;
                    var signature = _deviceKeys.SignCanonical(canonical);
                    return DeviceKeyStore.VerifyCanonical(
                        _deviceKeys.PublicKeyBase64(),
                        canonical,
                        signature);
                }
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
