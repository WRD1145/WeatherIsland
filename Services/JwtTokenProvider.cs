using System.Text;
using System.Text.Json;
using ClassIslandWeather.Models;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace ClassIslandWeather.Services;

/// <summary>
/// 和风天气认证失败异常。
/// </summary>
public class QWeatherAuthException : Exception
{
    public QWeatherAuthException(string message) : base(message) { }

    public QWeatherAuthException(string message, Exception innerException) : base(message, innerException) { }
}

/// <summary>
/// 生成并缓存和风天气 EdDSA (Ed25519) JWT。缓存按 API 端点隔离。
/// </summary>
public sealed class JwtTokenProvider
{
    private sealed record CachedToken(string Token, string CacheKey, DateTimeOffset ExpiresAt);

    private readonly object _sync = new();
    private readonly Dictionary<string, CachedToken> _tokens = new(StringComparer.Ordinal);

    /// <summary>
    /// 清空全部或指定 API 端点的 Token 缓存。
    /// </summary>
    public void Invalidate(string? profileId = null)
    {
        lock (_sync)
        {
            if (string.IsNullOrWhiteSpace(profileId))
                _tokens.Clear();
            else
                _tokens.Remove(profileId);
        }
    }

    /// <summary>
    /// 返回指定 API 端点当前可用的 JWT，必要时重新签发。
    /// </summary>
    public string GetToken(WeatherApiProfile profile)
    {
        var cacheKey = BuildCacheKey(profile);
        var key = string.IsNullOrWhiteSpace(profile.Id) ? cacheKey : profile.Id;
        var now = DateTimeOffset.UtcNow;

        lock (_sync)
        {
            if (_tokens.TryGetValue(key, out var cached) &&
                cached.CacheKey == cacheKey &&
                now < cached.ExpiresAt)
                return cached.Token;
        }

        var token = GenerateToken(profile, now);
        var expiresAt = now.AddSeconds(Math.Max(30, Math.Clamp(profile.JwtLifetimeSeconds, 60, 86400) - 60));

        lock (_sync)
        {
            _tokens[key] = new CachedToken(token, cacheKey, expiresAt);
        }

        return token;
    }

    private static string BuildCacheKey(WeatherApiProfile profile) =>
        string.Join('|', profile.ApiHost, profile.JwtKeyId, profile.JwtDeveloperId,
            profile.JwtProjectId, profile.JwtPrivateKeyPem, profile.JwtLifetimeSeconds);

    private static string GenerateToken(WeatherApiProfile profile, DateTimeOffset now)
    {
        var keyId = profile.JwtKeyId.Trim();
        var developerId = profile.JwtDeveloperId.Trim();
        var projectId = profile.JwtProjectId.Trim();

        if (string.IsNullOrWhiteSpace(keyId))
            throw new QWeatherAuthException($"API「{profile.Name}」的 JWT 凭据 ID（kid）未填写。");
        if (string.IsNullOrWhiteSpace(developerId))
            throw new QWeatherAuthException($"API「{profile.Name}」的 JWT 开发者 ID（iss）未填写。");
        if (string.IsNullOrWhiteSpace(projectId))
            throw new QWeatherAuthException($"API「{profile.Name}」的 JWT 项目 ID（sub）未填写。");
        if (string.IsNullOrWhiteSpace(profile.JwtPrivateKeyPem))
            throw new QWeatherAuthException($"API「{profile.Name}」的 JWT Ed25519 私钥未填写。");

        var lifetime = Math.Clamp(profile.JwtLifetimeSeconds, 60, 86400);
        var unixNow = now.ToUnixTimeSeconds();
        var iat = unixNow - 30; // 和风天气建议将签发时间设为当前时间之前 30 秒
        var exp = iat + lifetime;

        var header = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, string>
        {
            ["alg"] = "EdDSA",
            ["kid"] = keyId
        });
        var payload = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
        {
            ["iss"] = developerId,
            ["sub"] = projectId,
            ["iat"] = iat,
            ["exp"] = exp
        });

        var signingInput = $"{Base64UrlEncode(header)}.{Base64UrlEncode(payload)}";
        var privateKey = LoadPrivateKey(profile.JwtPrivateKeyPem);

        try
        {
            var signer = new Ed25519Signer();
            signer.Init(true, privateKey);
            var data = Encoding.ASCII.GetBytes(signingInput);
            signer.BlockUpdate(data, 0, data.Length);
            var signature = signer.GenerateSignature();
            return $"{signingInput}.{Base64UrlEncode(signature)}";
        }
        catch (Exception ex)
        {
            throw new QWeatherAuthException(
                $"API「{profile.Name}」使用 Ed25519 私钥签发 JWT 失败，请确认私钥为 PKCS#8 格式。", ex);
        }
    }

    private static string Base64UrlEncode(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>
    /// 读取 PEM 内容或 file: 前缀指定的私钥文件。
    /// </summary>
    private static Ed25519PrivateKeyParameters LoadPrivateKey(string input)
    {
        try
        {
            var content = input.Trim();
            if (content.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                var path = content[5..].Trim();
                if (string.IsNullOrWhiteSpace(path))
                    throw new QWeatherAuthException("JWT 私钥文件路径为空。");
                content = File.ReadAllText(path);
            }

            // 去掉 PEM 头尾和所有空白字符，剩下的应为 PKCS#8 DER 的 Base64 编码。
            content = content
                .Replace("-----BEGIN PRIVATE KEY-----", string.Empty)
                .Replace("-----END PRIVATE KEY-----", string.Empty)
                .Replace("-----BEGIN ED25519 PRIVATE KEY-----", string.Empty)
                .Replace("-----END ED25519 PRIVATE KEY-----", string.Empty);
            var base64 = new string(content.Where(c => !char.IsWhiteSpace(c)).ToArray());
            if (base64.Length == 0)
                throw new QWeatherAuthException("JWT 私钥内容为空。");

            var der = Convert.FromBase64String(base64);
            return PrivateKeyFactory.CreateKey(der) as Ed25519PrivateKeyParameters
                   ?? throw new QWeatherAuthException("私钥不是 Ed25519 格式，请在控制台重新生成密钥对。");
        }
        catch (QWeatherAuthException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new QWeatherAuthException("读取 Ed25519 私钥失败，请检查 PEM 内容或文件路径。", ex);
        }
    }
}
