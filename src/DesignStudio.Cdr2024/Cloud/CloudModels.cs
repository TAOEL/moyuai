using System;
using System.Collections.Generic;

namespace DesignStudio.Cdr2024.Cloud
{
    public sealed class CloudApiException : Exception
    {
        public CloudApiException(string code, string message, int statusCode, string correlationId)
            : base(message)
        {
            Code = code;
            StatusCode = statusCode;
            CorrelationId = correlationId;
        }

        public string Code { get; private set; }
        public int StatusCode { get; private set; }
        public string CorrelationId { get; private set; }
    }

    public sealed class CloudEntitlement
    {
        public string Key { get; set; }
        public object Value { get; set; }
    }

    public sealed class CloudAuthResult
    {
        public string AccessToken { get; set; }
        public int ExpiresIn { get; set; }
        public string RefreshToken { get; set; }
        public int RefreshExpiresIn { get; set; }
        public string UserId { get; set; }
        public string Email { get; set; }
        public string DisplayName { get; set; }
        public bool EmailVerified { get; set; }
        public string CorrelationId { get; set; }
    }

    public sealed class CloudDeviceInfo
    {
        public string DeviceId { get; set; }
        public string DeviceName { get; set; }
        public string Status { get; set; }
        public string CorrelationId { get; set; }
    }

    public sealed class CloudChallengeInfo
    {
        public string ChallengeId { get; set; }
        public string Nonce { get; set; }
        public string Operation { get; set; }
        public DateTime? ExpiresAt { get; set; }
        public string CorrelationId { get; set; }
    }

    public sealed class CloudLicenseInfo
    {
        public string LicenseId { get; set; }
        public string ActivationId { get; set; }
        public string Status { get; set; }
        public string LicenseToken { get; set; }
        public DateTime? TokenExpiresAt { get; set; }
        public int OfflineGraceSeconds { get; set; }
        public int RevocationEpoch { get; set; }
        public IList<CloudEntitlement> Entitlements { get; set; }
        public string CorrelationId { get; set; }
    }

    public sealed class CloudOfflineGrantInfo
    {
        public string GrantId { get; set; }
        public string OfflineGrant { get; set; }
        public string OfflineKeyId { get; set; }
        public DateTime? OfflineUntil { get; set; }
        public DateTime? LicenseExpiresAt { get; set; }
        public int OfflineGraceSeconds { get; set; }
        public int RevocationEpoch { get; set; }
        public IList<CloudEntitlement> Entitlements { get; set; }
        public string CorrelationId { get; set; }
    }

    public sealed class CloudLicenseStatus
    {
        public string LicenseId { get; set; }
        public string ProductId { get; set; }
        public string DeviceId { get; set; }
        public string Status { get; set; }
        public DateTime? TokenExpiresAt { get; set; }
        public DateTime? LastRefreshAt { get; set; }
        public int OfflineGraceSeconds { get; set; }
        public int RevocationEpoch { get; set; }
        public IList<CloudEntitlement> Entitlements { get; set; }
        public string CorrelationId { get; set; }
    }

    public sealed class CloudSessionState
    {
        public string ServerUrl { get; set; }
        public string UserId { get; set; }
        public string Email { get; set; }
        public string DisplayName { get; set; }
        public string AccessToken { get; set; }
        public string RefreshToken { get; set; }
        public DateTime? AccessExpiresAt { get; set; }
        public DateTime? RefreshExpiresAt { get; set; }
        public string DeviceId { get; set; }
        public string DeviceName { get; set; }
        public string LicenseId { get; set; }
        public string LicenseToken { get; set; }
        public DateTime? LicenseExpiresAt { get; set; }
        public int RevocationEpoch { get; set; }
        public int OfflineGraceSeconds { get; set; }
        public IList<CloudEntitlement> Entitlements { get; set; }
        public string LastError { get; set; }
        public DateTime? LastSyncAt { get; set; }
        public DateTime? UpdatedAt { get; set; }

        public bool HasAccessToken
        {
            get { return !string.IsNullOrEmpty(AccessToken); }
        }

        public bool HasDevice
        {
            get { return !string.IsNullOrEmpty(DeviceId); }
        }

        public bool HasLicense
        {
            get { return !string.IsNullOrEmpty(LicenseId) && !string.IsNullOrEmpty(LicenseToken); }
        }
    }

    public sealed class CloudStatusView
    {
        public bool LoggedIn { get; set; }
        public bool DeviceRegistered { get; set; }
        public bool LicenseActive { get; set; }
        public string Email { get; set; }
        public string DeviceId { get; set; }
        public string LicenseId { get; set; }
        public DateTime? LicenseExpiresAt { get; set; }
        public int RevocationEpoch { get; set; }
        public IList<CloudEntitlement> Entitlements { get; set; }
        public string LastError { get; set; }
        public DateTime? LastSyncAt { get; set; }
    }
}
