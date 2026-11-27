using System;
using System.Collections.Generic;

namespace Moyu.Cdr.Cloud
{
    public sealed class CloudApiException : Exception
    {
        public CloudApiException(string code, string message, int statusCode, string correlationId)
            : this(code, message, statusCode, correlationId, null)
        {
        }

        // reasons 只在服务端给了 details.reasons 时非空；面板据此把"哪一类违规"翻成中文，
        // 不含命中词本身（服务端从不回显违规原文）。
        public CloudApiException(
            string code,
            string message,
            int statusCode,
            string correlationId,
            IReadOnlyList<string> reasons)
            : base(message)
        {
            Code = code;
            StatusCode = statusCode;
            CorrelationId = correlationId;
            Reasons = reasons ?? new string[0];
        }

        public string Code { get; private set; }
        public int StatusCode { get; private set; }
        public string CorrelationId { get; private set; }
        public IReadOnlyList<string> Reasons { get; private set; }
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
        public int RevocationEpoch { get; set; }
        public IList<CloudEntitlement> Entitlements { get; set; }
        public IList<CloudModuleInfo> Modules { get; set; }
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
        public int RevocationEpoch { get; set; }
        public IList<CloudEntitlement> Entitlements { get; set; }
        public IList<CloudModuleInfo> Modules { get; set; }
        public string CorrelationId { get; set; }
    }

    public sealed class CloudModuleRelease
    {
        public string Version { get; set; }
        public string MinHostVersion { get; set; }
        public string MinBridgeVersion { get; set; }
        public string Sha256 { get; set; }
        public long SizeBytes { get; set; }
        public string ManifestJson { get; set; }
        public string Signature { get; set; }
        public string SignatureKeyId { get; set; }
        public string SignatureAlgorithm { get; set; }
        public int KeyringVersion { get; set; }
        public DateTime? SignedAt { get; set; }
        public string DownloadTicket { get; set; }
        public DateTime? DownloadExpiresAt { get; set; }
    }

    public sealed class CloudModuleInfo
    {
        public string Key { get; set; }
        public string Name { get; set; }
        public string Host { get; set; }
        public string Description { get; set; }
        public bool Free { get; set; }
        public IList<string> Commands { get; set; }
        public string State { get; set; }
        public string Source { get; set; }
        public DateTime? ValidTo { get; set; }
        public bool CanExecute { get; set; }
        public CloudModuleRelease LatestRelease { get; set; }
    }

    public sealed class CloudModuleCatalog
    {
        public string ProductId { get; set; }
        public string Host { get; set; }
        public IList<CloudModuleInfo> Modules { get; set; }
        public IList<CloudEntitlement> Entitlements { get; set; }
        public string CorrelationId { get; set; }
    }

    public sealed class CloudPlanInfo
    {
        public string Id { get; set; }
        public string Code { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public int PriceCents { get; set; }
        public string Currency { get; set; }
        public int? PeriodDays { get; set; }
        public int? DeviceLimit { get; set; }
        public IList<string> ModuleKeys { get; set; }
    }

    public sealed class CloudOrderInfo
    {
        public string OrderId { get; set; }
        public string PlanId { get; set; }
        public string Status { get; set; }
        public int AmountCents { get; set; }
        public string Currency { get; set; }
        public string CorrelationId { get; set; }
    }

    public sealed class CloudSyncRecord
    {
        public string Key { get; set; }
        public IDictionary<string, object> Value { get; set; }
        public int Revision { get; set; }
        public DateTime? UpdatedAt { get; set; }
    }

    public sealed class CloudSyncPushResult
    {
        public IList<CloudSyncApplied> Applied { get; set; }
        public IList<CloudSyncConflict> Conflicts { get; set; }
    }

    public sealed class CloudSyncApplied
    {
        public string Key { get; set; }
        public int Revision { get; set; }
    }

    public sealed class CloudSyncConflict
    {
        public string Key { get; set; }
        public int Revision { get; set; }
        public IDictionary<string, object> Value { get; set; }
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
        public IList<CloudEntitlement> Entitlements { get; set; }
        public IList<CloudModuleInfo> Modules { get; set; }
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
        public IList<CloudModuleInfo> Modules { get; set; }
        public string LastError { get; set; }
        public DateTime? LastSyncAt { get; set; }
        public DateTime? OnlineVerifiedAt { get; set; }
    }

    // C3-A2：发布、公告、反馈三个只读/写一次的运营数据模型。
    public sealed class CloudReleaseItem
    {
        public string ReleaseId { get; set; }
        public string Version { get; set; }
        public string Channel { get; set; }
        public string MinHostVersion { get; set; }
        public string Sha256 { get; set; }
        public long SizeBytes { get; set; }
        public string DownloadUrl { get; set; }
        public string Notes { get; set; }
        public bool Withdrawn { get; set; }
        public DateTime? PublishedAt { get; set; }
    }

    public sealed class CloudAnnouncementItem
    {
        public string AnnouncementId { get; set; }
        public string Title { get; set; }
        public string Body { get; set; }
        public string Level { get; set; }
        public bool Dismissible { get; set; }
        public DateTime? StartsAt { get; set; }
        public DateTime? EndsAt { get; set; }
    }

    public sealed class CloudFeedbackResult
    {
        public string FeedbackId { get; set; }
        public DateTime? ReceivedAt { get; set; }
        public string CorrelationId { get; set; }
    }
}
