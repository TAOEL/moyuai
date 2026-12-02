namespace Moyu.Platform.Sdk;

public static class DeviceChallengeOperations
{
    public const string LicenseActivate = "license.activate";
    public const string LicenseRefresh = "license.refresh";
    public const string LicenseEnsure = "license.ensure";
}

public sealed class DeviceClient
{
    private readonly MoyuClient _client;

    internal DeviceClient(MoyuClient client)
    {
        _client = client;
    }

    public Task<DeviceRegisterResponse> RegisterAsync(
        DeviceRegisterRequest request,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        var key = MoyuClient.IdempotencyKeyOrNew(idempotencyKey);
        return _client.PostAsync<DeviceRegisterResponse>(
            "devices/register",
            request,
            authenticated: true,
            retryable: true,
            key,
            cancellationToken);
    }

    public Task<DeviceListResponse> ListAsync(
        int limit = 20,
        string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        var path = $"devices?limit={Math.Clamp(limit, 1, 100)}";
        if (!string.IsNullOrWhiteSpace(cursor))
            path += $"&cursor={Uri.EscapeDataString(cursor)}";
        return _client.GetAsync<DeviceListResponse>(path, authenticated: true, cancellationToken);
    }

    public async Task UnbindAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        await _client.DeleteAsync($"devices/{Uri.EscapeDataString(deviceId)}", authenticated: true, cancellationToken);
    }

    public Task<ChallengeResponse> ChallengeAsync(
        string deviceId,
        string operation,
        CancellationToken cancellationToken = default)
    {
        if (operation is not (DeviceChallengeOperations.LicenseActivate
            or DeviceChallengeOperations.LicenseRefresh
            or DeviceChallengeOperations.LicenseEnsure))
        {
            throw new ArgumentException(
                "operation must be license.activate, license.refresh or license.ensure",
                nameof(operation));
        }

        return _client.PostAsync<ChallengeResponse>(
            $"devices/{Uri.EscapeDataString(deviceId)}/challenge?operation={Uri.EscapeDataString(operation)}",
            payload: null,
            authenticated: true,
            retryable: true,
            idempotencyKey: null,
            cancellationToken);
    }
}
