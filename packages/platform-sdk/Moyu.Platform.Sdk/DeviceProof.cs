using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Moyu.Platform.Sdk;

/// <summary>
/// 设备证明 canonical 字符串生成器。SDK 只拼接待签名文本和读取 license token 的 jti，
/// 不接触私钥；私钥签名由调用方完成（例如 Windows CNG/DPAPI 或宿主密钥库）。
/// </summary>
public static class DeviceProof
{
    private const string Version = "MOYU-DEVICE-PROOF-V1";

    public static string CanonicalEnsure(
        string challengeId,
        string nonce,
        string deviceId,
        string productId)
    {
        return string.Join('\n', Version, "license.ensure", challengeId, nonce, deviceId, productId);
    }

    public static string CanonicalActivate(
        string challengeId,
        string nonce,
        string deviceId,
        string productId,
        string? activationCode)
    {
        var codeHash = string.IsNullOrEmpty(activationCode)
            ? "-"
            : Sha256Hex(activationCode);
        return string.Join(
            '\n',
            Version,
            "license.activate",
            challengeId,
            nonce,
            deviceId,
            productId,
            codeHash);
    }

    public static string CanonicalRefresh(
        string challengeId,
        string nonce,
        string deviceId,
        string productId,
        string licenseToken)
    {
        return string.Join(
            '\n',
            Version,
            "license.refresh",
            challengeId,
            nonce,
            deviceId,
            productId,
            ExtractJti(licenseToken));
    }

    public static string Sha256Hex(string value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>
    /// 仅读取 JWT payload 的 jti，不校验签名；签名校验始终由服务端完成。
    /// </summary>
    public static string ExtractJti(string licenseToken)
    {
        var parts = licenseToken.Split('.');
        if (parts.Length != 3)
            throw new ArgumentException("License token is not a compact JWT", nameof(licenseToken));

        var payloadBytes = Base64UrlDecode(parts[1]);
        using var document = JsonDocument.Parse(payloadBytes);
        var jti = document.RootElement.TryGetProperty("jti", out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(jti))
            throw new ArgumentException("License token jti is missing", nameof(licenseToken));
        return jti;
    }

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded += new string('=', (4 - padded.Length % 4) % 4);
        return Convert.FromBase64String(padded);
    }
}
