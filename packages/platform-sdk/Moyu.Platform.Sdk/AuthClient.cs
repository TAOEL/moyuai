namespace Moyu.Platform.Sdk;

public sealed class AuthClient
{
    private readonly MoyuClient _client;

    internal AuthClient(MoyuClient client)
    {
        _client = client;
    }

    public async Task<AuthResponse> LoginAsync(
        string email,
        string password,
        CancellationToken cancellationToken = default)
    {
        var response = await _client.PostAsync<AuthResponse>(
            "auth/login",
            new { email, password },
            authenticated: false,
            retryable: false,
            idempotencyKey: null,
            cancellationToken);
        _client.SetTokens(response.Tokens);
        return response;
    }

    /// <summary>
    /// 刷新会轮换 refresh token，失败不自动重试，避免“响应丢失后重放旧 token”。
    /// </summary>
    public async Task<AuthResponse> RefreshAsync(
        string? refreshToken = null,
        CancellationToken cancellationToken = default)
    {
        var token = refreshToken ?? _client.RefreshToken;
        if (string.IsNullOrWhiteSpace(token))
            throw new MoyuApiException("REFRESH_INVALID", "Refresh token is required", 401);

        var response = await _client.PostAsync<AuthResponse>(
            "auth/refresh",
            new { refreshToken = token },
            authenticated: false,
            retryable: false,
            idempotencyKey: null,
            cancellationToken);
        _client.SetTokens(response.Tokens);
        return response;
    }

    public async Task LogoutAsync(bool allSessions = false, CancellationToken cancellationToken = default)
    {
        await _client.PostNoContentAsync(
            "auth/logout",
            new { allSessions },
            authenticated: true,
            retryable: false,
            idempotencyKey: null,
            cancellationToken);
        _client.ClearSession();
    }

    /// <summary>
    /// /me 受设备会话约束：登录后需要先完成设备注册和 license.ensure。
    /// </summary>
    public Task<ProfileResponse> GetMeAsync(CancellationToken cancellationToken = default)
    {
        return _client.GetAsync<ProfileResponse>("me", authenticated: true, cancellationToken);
    }
}
