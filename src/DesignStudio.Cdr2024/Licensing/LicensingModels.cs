using System;
using System.Collections.Generic;

namespace DesignStudio.Cdr2024.Licensing
{
    public sealed class LicenseEntitlement
    {
        public string Key { get; set; }
        public object Value { get; set; }
    }

    public sealed class OfflineGrantClaimsView
    {
        public string Issuer { get; set; }
        public string Audience { get; set; }
        public string Subject { get; set; }
        public string Jti { get; set; }
        public string TokenUse { get; set; }
        public string GrantVersion { get; set; }
        public string ProductId { get; set; }
        public string LicenseId { get; set; }
        public string DeviceId { get; set; }
        public string DeviceKeyFingerprint { get; set; }
        public IList<LicenseEntitlement> Entitlements { get; set; }
        public long ServerVerifiedAt { get; set; }
        public long Iat { get; set; }
        public long Nbf { get; set; }
        public long Exp { get; set; }
        public long OfflineUntil { get; set; }
        public long? LicenseExpiresAt { get; set; }
        public int RevocationEpoch { get; set; }
        public int OfflineGraceSeconds { get; set; }

        public bool HasEntitlement(string key)
        {
            if (string.IsNullOrEmpty(key) || Entitlements == null)
            {
                return false;
            }
            foreach (var item in Entitlements)
            {
                if (string.Equals(item.Key, key, StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }
    }

    public sealed class OfflineGrantExpectation
    {
        public string ProductId { get; set; }
        public string DeviceId { get; set; }
        public string DeviceKeyFingerprint { get; set; }
    }

    public sealed class OfflineGrantVerification
    {
        public bool IsValid { get; set; }
        public string Code { get; set; }
        public string Message { get; set; }
        public OfflineGrantClaimsView Claims { get; set; }

        public static OfflineGrantVerification Invalid(string code, string message)
        {
            return new OfflineGrantVerification { IsValid = false, Code = code, Message = message };
        }
    }

    public enum OfflineLicenseStatus
    {
        Active = 0,
        NoGrant = 1,
        Expired = 2,
        Revoked = 3,
        ClockRollback = 4,
        DeviceMismatch = 5,
        EntitlementMissing = 6,
        GrantInvalid = 7
    }

    public sealed class OfflineLicenseEvaluation
    {
        public OfflineLicenseStatus Status { get; set; }
        public string Code { get; set; }
        public bool FeaturesAllowed
        {
            get { return Status == OfflineLicenseStatus.Active; }
        }
        public long? OfflineUntilUtcSeconds { get; set; }
        public IList<string> EntitlementKeys { get; set; }

        public static OfflineLicenseEvaluation Deny(OfflineLicenseStatus status, string code)
        {
            return new OfflineLicenseEvaluation
            {
                Status = status,
                Code = code,
                EntitlementKeys = new List<string>()
            };
        }
    }

    public sealed class OnlineLicenseSnapshot
    {
        public string LicenseId { get; set; }
        public string ProductId { get; set; }
        public int RevocationEpoch { get; set; }
        public bool Revoked { get; set; }
        public bool LicenseActive { get; set; }
        public string OfflineGrantToken { get; set; }
    }

    public sealed class OfflineLicenseState
    {
        public string GrantToken { get; set; }
        public string GrantId { get; set; }
        public string LicenseId { get; set; }
        public string ProductId { get; set; }
        public string DeviceId { get; set; }
        public string DeviceKeyFingerprint { get; set; }
        public long OfflineUntil { get; set; }
        public long? LicenseExpiresAt { get; set; }
        public int RevocationEpoch { get; set; }
        public long LastObservedClockUtcTicks { get; set; }
        public long SavedAtUtcTicks { get; set; }
        public IList<string> EntitlementKeys { get; set; }
    }
}
