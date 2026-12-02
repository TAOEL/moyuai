using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Moyu.Platform.Sdk.Tests;

public sealed class SdkTests
{
    [Fact]
    public async Task Login_PersistsTokens_AndAuthorizesSubsequentRequest()
    {
        using var handler = new StubHandler();
        handler.EnqueueJson(200, """
            {"tokens":{"accessToken":"at-login","expiresIn":900,"refreshToken":"rt-login","refreshExpiresIn":2592000,"tokenType":"Bearer"},"user":{"userId":"usr_1","email":"a@example.test","displayName":"A","status":"active","emailVerified":true},"correlationId":"corr-login"}
            """);
        handler.EnqueueJson(200, """
            {"user":{"userId":"usr_1","email":"a@example.test","displayName":"A","status":"active","emailVerified":true},"correlationId":"corr-me"}
            """);

        using var client = NewClient(handler);
        var login = await client.Auth.LoginAsync("a@example.test", "secret");
        var me = await client.Auth.GetMeAsync();

        Assert.Equal("at-login", login.Tokens.AccessToken);
        Assert.Equal("rt-login", client.RefreshToken);
        Assert.Equal("at-login", client.AccessToken);
        Assert.Equal("usr_1", me.User.UserId);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("POST /auth/login", handler.Requests[0].Label);
        Assert.Contains("\"email\":\"a@example.test\"", handler.Requests[0].Body);
        Assert.Equal("GET /me", handler.Requests[1].Label);
        Assert.Equal("Bearer at-login", handler.Requests[1].Authorization);
        Assert.Equal("corr-test", handler.Requests[1].CorrelationId);
    }

    [Fact]
    public async Task ApiError_MapsStructuredEnvelope()
    {
        using var handler = new StubHandler();
        handler.EnqueueJson(403, """
            {"error":{"code":"DEVICE_BINDING_REQUIRED","category":"authorization","message":"Bind a device first","retryable":false,"correlationId":"corr-server","details":{"hint":"ensure"}}}
            """);

        using var client = NewClient(handler);
        client.SetSession("at");
        var exception = await Assert.ThrowsAsync<MoyuApiException>(() =>
            client.Catalog.GetAsync("prod_moyu_cdr", "cdr"));

        Assert.Equal("DEVICE_BINDING_REQUIRED", exception.Code);
        Assert.Equal(403, exception.StatusCode);
        Assert.False(exception.Retryable);
        Assert.Equal("corr-server", exception.CorrelationId);
        Assert.Equal("ensure", exception.Details?.GetProperty("hint").GetString());
    }

    [Fact]
    public async Task Get_RetriesTransientFailure()
    {
        using var handler = new StubHandler();
        handler.EnqueueJson(503, """{"error":{"code":"DEPENDENCY_UNAVAILABLE","message":"down","retryable":true,"correlationId":"c1"}}""");
        handler.EnqueueJson(200, """{"plans":[]}""");

        using var client = NewClient(handler);
        client.SetSession("at");
        var plans = await client.Commerce.GetPlansAsync();

        Assert.NotNull(plans);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("GET /commerce/plans", handler.Requests[1].Label);
    }

    [Fact]
    public async Task CommercePlan_AllowsNullPeriodForFreePlan()
    {
        using var handler = new StubHandler();
        handler.EnqueueJson(200, """
            {"plans":[{"id":"plan_free","code":"free","name":"免费版","priceCents":0,"currency":"CNY","periodDays":null,"deviceLimit":3,"modules":[]}]}
            """);

        using var client = NewClient(handler);
        client.SetSession("at");
        var plans = await client.Commerce.GetPlansAsync();

        Assert.Single(plans.Plans);
        Assert.Null(plans.Plans[0].PeriodDays);
        Assert.Equal(3, plans.Plans[0].DeviceLimit);
    }

    [Fact]
    public void DeviceProof_ProducesServerCanonicalStrings()
    {
        var ensure = DeviceProof.CanonicalEnsure("chl_1", "nonce", "dev_1", "prod_moyu_cdr");
        Assert.Equal(
            "MOYU-DEVICE-PROOF-V1\nlicense.ensure\nchl_1\nnonce\ndev_1\nprod_moyu_cdr",
            ensure);

        var activate = DeviceProof.CanonicalActivate("chl_1", "nonce", "dev_1", "prod_moyu_cdr", "CODE-123");
        Assert.Equal(
            "MOYU-DEVICE-PROOF-V1\nlicense.activate\nchl_1\nnonce\ndev_1\nprod_moyu_cdr\n" +
            DeviceProof.Sha256Hex("CODE-123"),
            activate);

        var token = "x." + Base64Url("""{"jti":"lt_test123","sub":"dev_1"}""") + ".z";
        var refresh = DeviceProof.CanonicalRefresh("chl_1", "nonce", "dev_1", "prod_moyu_cdr", token);
        Assert.Equal(
            "MOYU-DEVICE-PROOF-V1\nlicense.refresh\nchl_1\nnonce\ndev_1\nprod_moyu_cdr\nlt_test123",
            refresh);
        Assert.Equal("lt_test123", DeviceProof.ExtractJti(token));
    }

    [Fact]
    public async Task Ensure_ChallengesThenSignsAndPostsCanonicalBody()
    {
        using var handler = new StubHandler();
        handler.EnqueueJson(200, """
            {"challenge":{"challengeId":"chl_12345678","nonce":"n-1","operation":"license.ensure","expiresAt":"2026-11-25T00:00:00Z"},"correlationId":"corr-ch"}
            """);
        handler.EnqueueJson(200, """
            {"license":{"licenseId":"lic_1","activationId":"act_1","status":"active","licenseToken":"tok","tokenExpiresAt":"2026-11-26T00:00:00Z","revocationEpoch":0,"entitlements":[],"modules":[]},"correlationId":"corr-en"}
            """);

        using var client = NewClient(handler);
        client.SetSession("at");
        var canonicalSeen = "";
        var result = await client.Licenses.EnsureAsync(
            "prod_moyu_cdr",
            "dev_12345678",
            canonical =>
            {
                canonicalSeen = canonical;
                return "signed-value";
            });

        Assert.Equal("act_1", result.License.ActivationId);
        Assert.Equal(
            "MOYU-DEVICE-PROOF-V1\nlicense.ensure\nchl_12345678\nn-1\ndev_12345678\nprod_moyu_cdr",
            canonicalSeen);
        Assert.Equal("POST /devices/dev_12345678/challenge?operation=license.ensure", handler.Requests[0].Label);
        Assert.Contains("\"signature\":\"signed-value\"", handler.Requests[1].Body);
        Assert.DoesNotContain("activationCode", handler.Requests[1].Body);
    }

    [Fact]
    public void InvalidChallengeOperation_FailsBeforeNetwork()
    {
        using var handler = new StubHandler();
        using var client = NewClient(handler);
        Assert.Throws<ArgumentException>(() =>
            client.Devices.ChallengeAsync("dev_12345678", "license.revoke").GetAwaiter().GetResult());
        Assert.Empty(handler.Requests);
    }

    private static MoyuClient NewClient(StubHandler handler)
    {
        return new MoyuClient(new MoyuClientOptions
        {
            BaseAddress = new Uri("http://127.0.0.1:3000"),
            MaxRetries = 2,
            Timeout = TimeSpan.FromSeconds(5),
            CorrelationIdFactory = () => "corr-test",
            HttpClient = new HttpClient(handler),
        });
    }

    private static string Base64Url(string json)
    {
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}

internal sealed record RecordedRequest(
    string Method,
    string PathAndQuery,
    string Body,
    string? Authorization,
    string? CorrelationId,
    string? IdempotencyKey)
{
    public string Label => $"{Method} {PathAndQuery}";
}

internal sealed class StubHandler : HttpMessageHandler, IDisposable
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = [];
    public List<RecordedRequest> Requests { get; } = [];

    public void EnqueueJson(int status, string json)
    {
        _responses.Enqueue(_ => new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        });
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(
            request.Method.Method,
            request.RequestUri!.PathAndQuery,
            body,
            request.Headers.Authorization?.ToString(),
            request.Headers.TryGetValues("x-correlation-id", out var correlations) ? correlations.FirstOrDefault() : null,
            request.Headers.TryGetValues("Idempotency-Key", out var keys) ? keys.FirstOrDefault() : null));

        if (_responses.Count == 0)
            return new HttpResponseMessage(HttpStatusCode.InternalServerError);
        return _responses.Dequeue()(request);
    }
}
