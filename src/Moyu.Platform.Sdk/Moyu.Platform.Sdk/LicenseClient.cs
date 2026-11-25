namespace Moyu.Platform.Sdk;

public static class LicenseAuthorizationSources
{
    public const string ActivationCode = "activationCode";
    public const string ExistingLicense = "existingLicense";
}

public sealed class LicenseClient
{
    private readonly MoyuClient _client;

    internal LicenseClient(MoyuClient client)
    {
        _client = client;
    }

    /// <summary>
    /// 完整激活流程：申请 license.activate challenge → 生成 canonical → 调用方签名 → 提交激活。
    /// signer 返回 Base64 签名，私钥不进入 SDK。
    /// </summary>
    public async Task<LicenseResultResponse> ActivateAsync(
        string productId,
        string deviceId,
        string authorizationSource,
        Func<string, string> signer,
        string? activationCode = null,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        if (authorizationSource == LicenseAuthorizationSources.ActivationCode
            && string.IsNullOrWhiteSpace(activationCode))
        {
            throw new ArgumentException("activationCode is required for authorizationSource=activationCode", nameof(activationCode));
        }
        if (authorizationSource == LicenseAuthorizationSources.ExistingLicense
            && !string.IsNullOrWhiteSpace(activationCode))
        {
            throw new ArgumentException("authorizationSource=existingLicense cannot carry activationCode", nameof(activationCode));
        }
        if (authorizationSource is not (LicenseAuthorizationSources.ActivationCode or LicenseAuthorizationSources.ExistingLicense))
            throw new ArgumentException("Unknown authorizationSource", nameof(authorizationSource));

        var challenge = await _client.Devices.ChallengeAsync(
            deviceId,
            DeviceChallengeOperations.LicenseActivate,
            cancellationToken);
        var canonical = DeviceProof.CanonicalActivate(
            challenge.Challenge.ChallengeId,
            challenge.Challenge.Nonce,
            deviceId,
            productId,
            authorizationSource == LicenseAuthorizationSources.ActivationCode ? activationCode : null);
        var signature = signer(canonical);
        var key = MoyuClient.IdempotencyKeyOrNew(idempotencyKey);

        return await _client.PostAsync<LicenseResultResponse>(
            "licenses/activate",
            new
            {
                productId,
                deviceId,
                challengeId = challenge.Challenge.ChallengeId,
                signature,
                authorizationSource,
                activationCode,
            },
            authenticated: true,
            retryable: true,
            key,
            cancellationToken);
    }

    /// <summary>
    /// 登录后静默开通/续期：license.ensure 只证明当前离线设备持有私钥。
    /// </summary>
    public async Task<LicenseEnsureResponse> EnsureAsync(
        string productId,
        string deviceId,
        Func<string, string> signer,
        CancellationToken cancellationToken = default)
    {
        var challenge = await _client.Devices.ChallengeAsync(
            deviceId,
            DeviceChallengeOperations.LicenseEnsure,
            cancellationToken);
        var canonical = DeviceProof.CanonicalEnsure(
            challenge.Challenge.ChallengeId,
            challenge.Challenge.Nonce,
            deviceId,
            productId);
        var signature = signer(canonical);

        return await _client.PostAsync<LicenseEnsureResponse>(
            "licenses/ensure",
            new
            {
                productId,
                deviceId,
                challengeId = challenge.Challenge.ChallengeId,
                signature,
            },
            authenticated: true,
            retryable: true,
            idempotencyKey: null,
            cancellationToken);
    }

    /// <summary>
    /// 刷新 license token：服务端会把 token 轮换，因此签名原串包含旧 token 的 jti。
    /// </summary>
    public async Task<LicenseResultResponse> RefreshAsync(
        string productId,
        string deviceId,
        string licenseToken,
        Func<string, string> signer,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        var challenge = await _client.Devices.ChallengeAsync(
            deviceId,
            DeviceChallengeOperations.LicenseRefresh,
            cancellationToken);
        var canonical = DeviceProof.CanonicalRefresh(
            challenge.Challenge.ChallengeId,
            challenge.Challenge.Nonce,
            deviceId,
            productId,
            licenseToken);
        var signature = signer(canonical);
        var key = MoyuClient.IdempotencyKeyOrNew(idempotencyKey);

        return await _client.PostAsync<LicenseResultResponse>(
            "licenses/refresh",
            new
            {
                productId,
                deviceId,
                challengeId = challenge.Challenge.ChallengeId,
                signature,
                licenseToken,
            },
            authenticated: true,
            retryable: true,
            key,
            cancellationToken);
    }

    public Task<LicenseStatusResponse> GetStatusAsync(
        string productId,
        string deviceId,
        CancellationToken cancellationToken = default)
    {
        var path = $"licenses/status?productId={Uri.EscapeDataString(productId)}&deviceId={Uri.EscapeDataString(deviceId)}";
        return _client.GetAsync<LicenseStatusResponse>(path, authenticated: true, cancellationToken);
    }

    /// <summary>
    /// 契约保留该方法仅用于显式呈现 OFFLINE_DISABLED（410）；当前服务端不会签发离线授权。
    /// </summary>
    public Task<LicenseResultResponse> RequestOfflineGrantAsync(
        string productId,
        string deviceId,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        var key = MoyuClient.IdempotencyKeyOrNew(idempotencyKey);
        return _client.PostAsync<LicenseResultResponse>(
            "licenses/offline-grant",
            new { productId, deviceId },
            authenticated: true,
            retryable: true,
            key,
            cancellationToken);
    }
}
