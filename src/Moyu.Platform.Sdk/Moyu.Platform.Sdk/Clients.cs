namespace Moyu.Platform.Sdk;

public sealed class EntitlementClient
{
    private readonly MoyuClient _client;

    internal EntitlementClient(MoyuClient client)
    {
        _client = client;
    }

    public Task<EntitlementsResponse> ListAsync(
        string productId,
        string deviceId,
        CancellationToken cancellationToken = default)
    {
        var path = $"entitlements?productId={Uri.EscapeDataString(productId)}&deviceId={Uri.EscapeDataString(deviceId)}";
        return _client.GetAsync<EntitlementsResponse>(path, authenticated: true, cancellationToken);
    }
}

public sealed class CatalogClient
{
    private readonly MoyuClient _client;

    internal CatalogClient(MoyuClient client)
    {
        _client = client;
    }

    /// <summary>
    /// host 取 cdr、photoshop、illustrator 等宿主标识；目录只返回当前账号可执行状态与公开最新发布信息。
    /// </summary>
    public Task<ModuleCatalogResponse> GetAsync(
        string productId,
        string host,
        CancellationToken cancellationToken = default)
    {
        var path = $"modules/catalog?productId={Uri.EscapeDataString(productId)}&host={Uri.EscapeDataString(host)}";
        return _client.GetAsync<ModuleCatalogResponse>(path, authenticated: true, cancellationToken);
    }
}

public sealed class CommerceClient
{
    private readonly MoyuClient _client;

    internal CommerceClient(MoyuClient client)
    {
        _client = client;
    }

    public Task<CommercePlansResponse> GetPlansAsync(CancellationToken cancellationToken = default)
    {
        return _client.GetAsync<CommercePlansResponse>("commerce/plans", authenticated: true, cancellationToken);
    }

    public Task<List<CommerceOrder>> ListOrdersAsync(CancellationToken cancellationToken = default)
    {
        return _client.GetAsync<List<CommerceOrder>>("commerce/orders", authenticated: true, cancellationToken);
    }
}
