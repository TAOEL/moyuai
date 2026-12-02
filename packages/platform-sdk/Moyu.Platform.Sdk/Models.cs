using System.Text.Json;

namespace Moyu.Platform.Sdk;

public sealed class AuthTokens
{
    public string AccessToken { get; set; } = "";
    public int ExpiresIn { get; set; }
    public string RefreshToken { get; set; } = "";
    public int RefreshExpiresIn { get; set; }
    public string TokenType { get; set; } = "Bearer";
}

public sealed class UserProfile
{
    public string UserId { get; set; } = "";
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Status { get; set; } = "";
    public bool EmailVerified { get; set; }
    public DateTimeOffset? EmailVerifiedAt { get; set; }
}

public sealed class AuthResponse
{
    public AuthTokens Tokens { get; set; } = new();
    public UserProfile User { get; set; } = new();
    public string CorrelationId { get; set; } = "";
}

public sealed class ProfileResponse
{
    public UserProfile User { get; set; } = new();
    public string CorrelationId { get; set; } = "";
}

public sealed class DeviceSummary
{
    public string DeviceId { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public string Platform { get; set; } = "";
    public string Host { get; set; } = "";
    public string AppVersion { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastSeenAt { get; set; }
}

public sealed class DeviceRegisterResponse
{
    public DeviceSummary Device { get; set; } = new();
    public string CorrelationId { get; set; } = "";
}

public sealed class DeviceListResponse
{
    public List<DeviceSummary> Items { get; set; } = [];
    public string? NextCursor { get; set; }
    public string CorrelationId { get; set; } = "";
}

public sealed class DeviceRegisterRequest
{
    public string InstallId { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public string Platform { get; set; } = "windows";
    public string Host { get; set; } = "";
    public string AppVersion { get; set; } = "";
    public string KeyAlgorithm { get; set; } = "RS256";
    /// <summary>Base64(DER SPKI) 公钥；私钥必须留在调用方或系统密钥库中。</summary>
    public string PublicKey { get; set; } = "";
}

public sealed class Challenge
{
    public string ChallengeId { get; set; } = "";
    public string Nonce { get; set; } = "";
    public string Operation { get; set; } = "";
    public DateTimeOffset ExpiresAt { get; set; }
}

public sealed class ChallengeResponse
{
    public Challenge Challenge { get; set; } = new();
    public string CorrelationId { get; set; } = "";
}

public sealed class Entitlement
{
    public string Key { get; set; } = "";
    public JsonElement Value { get; set; }
    public DateTimeOffset? ValidFrom { get; set; }
    public DateTimeOffset? ValidTo { get; set; }
}

public class EffectiveModule
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Host { get; set; } = "";
    public string? Description { get; set; }
    public bool Free { get; set; }
    public List<string> Commands { get; set; } = [];
    public string State { get; set; } = "";
    public string Source { get; set; } = "";
    public DateTimeOffset? ValidTo { get; set; }
    public bool CanExecute { get; set; }
}

public sealed class ModuleReleaseInfo
{
    public string Version { get; set; } = "";
    public string MinHostVersion { get; set; } = "";
    public string MinBridgeVersion { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long SizeBytes { get; set; }
    public string DownloadUrl { get; set; } = "";
    public string Signature { get; set; } = "";
    public string SignatureKeyId { get; set; } = "";
}

public sealed class ModuleCatalogEntry : EffectiveModule
{
    public ModuleReleaseInfo? LatestRelease { get; set; }
}

public sealed class ModuleCatalogResponse
{
    public string ProductId { get; set; } = "";
    public string Host { get; set; } = "";
    public List<ModuleCatalogEntry> Modules { get; set; } = [];
    public List<Entitlement> Entitlements { get; set; } = [];
}

public sealed class LicenseTokenResult
{
    public string LicenseId { get; set; } = "";
    public string ActivationId { get; set; } = "";
    public string Status { get; set; } = "";
    public string LicenseToken { get; set; } = "";
    public DateTimeOffset TokenExpiresAt { get; set; }
    public int RevocationEpoch { get; set; }
    public List<Entitlement> Entitlements { get; set; } = [];
    public List<EffectiveModule> Modules { get; set; } = [];
}

public sealed class LicenseResultResponse
{
    public LicenseTokenResult License { get; set; } = new();
    public string CorrelationId { get; set; } = "";
}

public sealed class LicenseStatus
{
    public string LicenseId { get; set; } = "";
    public string ProductId { get; set; } = "";
    public string DeviceId { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTimeOffset? TokenExpiresAt { get; set; }
    public DateTimeOffset? LastRefreshAt { get; set; }
    public int RevocationEpoch { get; set; }
    public List<Entitlement> Entitlements { get; set; } = [];
    public List<EffectiveModule> Modules { get; set; } = [];
}

public sealed class LicenseStatusResponse
{
    public LicenseStatus License { get; set; } = new();
    public string CorrelationId { get; set; } = "";
}

public sealed class LicenseEnsureResponse
{
    public LicenseTokenResult License { get; set; } = new();
    public string CorrelationId { get; set; } = "";
}

public sealed class EntitlementsResponse
{
    public List<Entitlement> Items { get; set; } = [];
    public List<EffectiveModule> Modules { get; set; } = [];
    public string CorrelationId { get; set; } = "";
}

public sealed class PlanModule
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string Host { get; set; } = "";
}

public sealed class CommercePlan
{
    public string Id { get; set; } = "";
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public int PriceCents { get; set; }
    public string Currency { get; set; } = "";
    /// <summary>免费套餐没有周期，服务端返回 null。</summary>
    public int? PeriodDays { get; set; }
    public int DeviceLimit { get; set; }
    public List<PlanModule> Modules { get; set; } = [];
}

public sealed class CommercePlansResponse
{
    public List<CommercePlan> Plans { get; set; } = [];
}

public sealed class CommerceOrder
{
    public string Id { get; set; } = "";
    public string UserId { get; set; } = "";
    public string PlanId { get; set; } = "";
    public string Status { get; set; } = "";
    public int AmountCents { get; set; }
    public string Currency { get; set; } = "";
    public string Provider { get; set; } = "";
    public string Source { get; set; } = "";
    public DateTimeOffset? PaidAt { get; set; }
    public DateTimeOffset? CreatedAt { get; set; }
}
