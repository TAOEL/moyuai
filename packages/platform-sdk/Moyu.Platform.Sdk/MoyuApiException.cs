using System.Text.Json;

namespace Moyu.Platform.Sdk;

/// <summary>
/// Cloud API 返回的结构化错误。未知错误码统一保留原始 code，调用方按 retryable 决定是否重试。
/// </summary>
public sealed class MoyuApiException : Exception
{
    public MoyuApiException(
        string code,
        string message,
        int statusCode = 0,
        bool retryable = false,
        string? category = null,
        string? correlationId = null,
        JsonElement? details = null)
        : base(message)
    {
        Code = code;
        StatusCode = statusCode;
        Retryable = retryable;
        Category = category ?? (statusCode == 0 ? "network" : "protocol");
        CorrelationId = correlationId;
        Details = details;
    }

    public string Code { get; }
    public int StatusCode { get; }
    public bool Retryable { get; }
    public string Category { get; }
    public string? CorrelationId { get; }
    public JsonElement? Details { get; }

    internal static MoyuApiException FromResponse(int statusCode, string? body, string? fallbackCorrelationId)
    {
        var code = statusCode == 0 ? "CLOUD_UNAVAILABLE" : "INTERNAL_ERROR";
        var message = statusCode == 0 ? "Network request failed" : $"HTTP {statusCode}";
        var retryable = statusCode is 429 or 503 or >= 500;
        var category = statusCode == 0 ? "network" : "protocol";
        string? correlationId = fallbackCorrelationId;
        JsonElement? details = null;

        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
                {
                    if (error.TryGetProperty("code", out var codeElement) && codeElement.ValueKind == JsonValueKind.String)
                        code = codeElement.GetString() ?? code;
                    if (error.TryGetProperty("message", out var messageElement) && messageElement.ValueKind == JsonValueKind.String)
                        message = messageElement.GetString() ?? message;
                    if (error.TryGetProperty("retryable", out var retryableElement) && retryableElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        retryable = retryableElement.GetBoolean();
                    if (error.TryGetProperty("category", out var categoryElement) && categoryElement.ValueKind == JsonValueKind.String)
                        category = categoryElement.GetString() ?? category;
                    if (error.TryGetProperty("correlationId", out var correlationElement) && correlationElement.ValueKind == JsonValueKind.String)
                        correlationId = correlationElement.GetString() ?? correlationId;
                    if (error.TryGetProperty("details", out var detailsElement))
                        details = detailsElement.Clone();
                }
            }
            catch (JsonException)
            {
                // 非 JSON 响应保留 HTTP 状态与原始消息，不吞掉调用方需要的 correlationId。
            }
        }

        return new MoyuApiException(code, message, statusCode, retryable, category, correlationId, details);
    }

    public override string ToString()
    {
        var correlation = CorrelationId is null ? "" : $", correlationId={CorrelationId}";
        return $"MoyuApiException({Code}, status={StatusCode}, retryable={Retryable}{correlation}): {Message}";
    }
}
