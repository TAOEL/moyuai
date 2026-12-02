using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Moyu.Platform.Sdk;

public sealed class MoyuClientOptions
{
    public required Uri BaseAddress { get; init; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(15);
    public int MaxRetries { get; init; } = 2;
    public Func<string>? CorrelationIdFactory { get; init; }
    public HttpClient? HttpClient { get; init; }
}

/// <summary>
/// 最小平台客户端：只做 HTTP 契约、错误映射、超时与有限重试，不保存任何私钥或磁盘凭据。
/// AccessToken/RefreshToken 只存在内存中，调用方也可以完全自行管理并通过 SetSession 注入。
/// </summary>
public sealed class MoyuClient : IDisposable
{
    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly Uri _baseAddress;
    private readonly HttpClient _http;
    private readonly bool _ownsHttpClient;
    private readonly TimeSpan _timeout;
    private readonly int _maxRetries;
    private readonly Func<string>? _correlationIdFactory;
    private string? _accessToken;
    private string? _refreshToken;

    public MoyuClient(MoyuClientOptions options)
    {
        if (!options.BaseAddress.IsAbsoluteUri)
            throw new ArgumentException("BaseAddress must be an absolute URI", nameof(options));
        _baseAddress = new Uri(options.BaseAddress.ToString().TrimEnd('/') + "/");
        _ownsHttpClient = options.HttpClient is null;
        _http = options.HttpClient ?? new HttpClient();
        _timeout = options.Timeout <= TimeSpan.Zero ? TimeSpan.FromSeconds(15) : options.Timeout;
        _maxRetries = Math.Clamp(options.MaxRetries, 0, 5);
        _correlationIdFactory = options.CorrelationIdFactory;

        Auth = new AuthClient(this);
        Devices = new DeviceClient(this);
        Licenses = new LicenseClient(this);
        Entitlements = new EntitlementClient(this);
        Catalog = new CatalogClient(this);
        Commerce = new CommerceClient(this);
    }

    public AuthClient Auth { get; }
    public DeviceClient Devices { get; }
    public LicenseClient Licenses { get; }
    public EntitlementClient Entitlements { get; }
    public CatalogClient Catalog { get; }
    public CommerceClient Commerce { get; }

    public string? AccessToken => _accessToken;
    public string? RefreshToken => _refreshToken;

    public void SetSession(string? accessToken, string? refreshToken = null)
    {
        _accessToken = string.IsNullOrWhiteSpace(accessToken) ? null : accessToken;
        _refreshToken = string.IsNullOrWhiteSpace(refreshToken) ? null : refreshToken;
    }

    internal void SetTokens(AuthTokens tokens)
    {
        _accessToken = tokens.AccessToken;
        _refreshToken = tokens.RefreshToken;
    }

    internal void ClearSession()
    {
        _accessToken = null;
        _refreshToken = null;
    }

    internal static string IdempotencyKeyOrNew(string? idempotencyKey)
    {
        return string.IsNullOrWhiteSpace(idempotencyKey)
            ? $"sdk-{Guid.NewGuid():N}"
            : idempotencyKey.Trim();
    }

    internal Task<T> GetAsync<T>(string path, bool authenticated, CancellationToken cancellationToken)
    {
        return SendAsync<T>(HttpMethod.Get, path, null, authenticated, true, null, cancellationToken);
    }

    internal Task<T> PostAsync<T>(
        string path,
        object? payload,
        bool authenticated,
        bool retryable,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        return SendAsync<T>(HttpMethod.Post, path, payload, authenticated, retryable, idempotencyKey, cancellationToken);
    }

    internal async Task PostNoContentAsync(
        string path,
        object? payload,
        bool authenticated,
        bool retryable,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        await SendAsync<NoContent>(HttpMethod.Post, path, payload, authenticated, retryable, idempotencyKey, cancellationToken);
    }

    internal async Task DeleteAsync(string path, bool authenticated, CancellationToken cancellationToken)
    {
        await SendAsync<NoContent>(HttpMethod.Delete, path, null, authenticated, false, null, cancellationToken);
    }

    private async Task<T> SendAsync<T>(
        HttpMethod method,
        string path,
        object? payload,
        bool authenticated,
        bool retryable,
        string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (authenticated && string.IsNullOrWhiteSpace(_accessToken))
            throw new MoyuApiException("UNAUTHORIZED", "Access token is required; call Auth.LoginAsync or SetSession first", 401);

        var correlationId = _correlationIdFactory?.Invoke() ?? $"sdk-{Guid.NewGuid():N}";
        var requestUri = new Uri(_baseAddress, path.TrimStart('/'));
        Exception? lastError = null;

        for (var attempt = 0; attempt <= (retryable ? _maxRetries : 0); attempt += 1)
        {
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(_timeout);
            try
            {
                using var request = new HttpRequestMessage(method, requestUri);
                request.Headers.TryAddWithoutValidation("x-correlation-id", correlationId);
                if (!string.IsNullOrWhiteSpace(_accessToken))
                    request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {_accessToken}");
                if (!string.IsNullOrWhiteSpace(idempotencyKey))
                    request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
                if (payload is not null)
                    request.Content = JsonContent.Create(payload, options: JsonOptions);

                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutSource.Token);
                var body = await response.Content.ReadAsStringAsync(timeoutSource.Token);
                if (!response.IsSuccessStatusCode)
                {
                    if (retryable && attempt < _maxRetries && ShouldRetry(response.StatusCode))
                    {
                        await DelayForRetryAsync(response, attempt, cancellationToken);
                        continue;
                    }
                    throw MoyuApiException.FromResponse((int)response.StatusCode, body, correlationId);
                }

                if (typeof(T) == typeof(NoContent))
                    return (T)(object)NoContent.Value;
                if (string.IsNullOrWhiteSpace(body))
                    return default!;

                var result = JsonSerializer.Deserialize<T>(body, JsonOptions);
                if (result is null)
                    throw new MoyuApiException("INVALID_ARGUMENT", "Response body could not be parsed", 502, true, "protocol", correlationId);
                return result;
            }
            catch (MoyuApiException)
            {
                throw;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                lastError = new TimeoutException($"Moyu API request timed out after {_timeout.TotalSeconds:0.#}s");
                if (attempt >= _maxRetries || !retryable)
                    throw new MoyuApiException("CLOUD_UNAVAILABLE", lastError.Message, 0, true, "network", correlationId);
            }
            catch (HttpRequestException error)
            {
                lastError = error;
                if (attempt >= _maxRetries || !retryable)
                {
                    throw new MoyuApiException(
                        "CLOUD_UNAVAILABLE",
                        $"Moyu API is unreachable: {error.Message}",
                        0,
                        true,
                        "network",
                        correlationId);
                }
            }

            if (attempt < _maxRetries && retryable)
                await Task.Delay(TimeSpan.FromMilliseconds(250 * (1 << attempt)), cancellationToken);
        }

        throw new MoyuApiException(
            "CLOUD_UNAVAILABLE",
            lastError?.Message ?? "Moyu API request failed",
            0,
            true,
            "network",
            correlationId);
    }

    private async Task DelayForRetryAsync(HttpResponseMessage response, int attempt, CancellationToken cancellationToken)
    {
        var retryAfter = response.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta && delta > TimeSpan.Zero)
        {
            await Task.Delay(delta, cancellationToken);
            return;
        }
        if (retryAfter?.Date is { } date)
        {
            var wait = date - DateTimeOffset.UtcNow;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken);
                return;
            }
        }
        await Task.Delay(TimeSpan.FromMilliseconds(250 * (1 << attempt)), cancellationToken);
    }

    private static bool ShouldRetry(HttpStatusCode statusCode)
    {
        return statusCode is HttpStatusCode.RequestTimeout
            or HttpStatusCode.TooManyRequests
            or HttpStatusCode.InternalServerError
            or HttpStatusCode.BadGateway
            or HttpStatusCode.ServiceUnavailable
            or HttpStatusCode.GatewayTimeout;
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
            _http.Dispose();
    }

    private sealed class NoContent
    {
        internal static readonly NoContent Value = new();
    }
}
