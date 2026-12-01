using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using ClassIslandWeather.Models;

namespace ClassIslandWeather.Services;

/// <summary>
/// 和风天气 API 调用失败异常。
/// </summary>
public class QWeatherException : Exception
{
    public QWeatherException(string message) : base(message) { }

    public QWeatherException(string message, Exception innerException) : base(message, innerException) { }

    public QWeatherException(string message, string? code, HttpStatusCode statusCode) : base(message)
    {
        Code = code;
        StatusCode = statusCode;
    }

    public string? Code { get; }

    public HttpStatusCode StatusCode { get; }
}

/// <summary>
/// 和风天气 API 客户端，支持 JWT 和 API KEY 两种认证方式。
/// 每个请求显式指定一个 API 端点，便于多 API 切换和故障转移。
/// </summary>
public sealed class QWeatherClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
    };

    private readonly HttpClient _httpClient;
    private readonly PluginSettings _settings;
    private readonly JwtTokenProvider _tokenProvider;

    public QWeatherClient(HttpClient httpClient, PluginSettings settings, JwtTokenProvider tokenProvider)
    {
        _httpClient = httpClient;
        _settings = settings;
        _tokenProvider = tokenProvider;
    }

    /// <summary>
    /// 获取实时天气。
    /// </summary>
    public Task<CurrentWeatherResponse> GetCurrentWeatherAsync(
        WeatherApiProfile profile,
        CancellationToken cancellationToken = default)
    {
        var (lat, lon) = GetCoordinates();
        return GetAsync<CurrentWeatherResponse>(
            profile,
            $"/weather/v1/current/{lat}/{lon}",
            new[] { new KeyValuePair<string, string>("localTime", "true") },
            cancellationToken);
    }

    /// <summary>
    /// 获取每日天气预报。
    /// </summary>
    public Task<DailyForecastResponse> GetDailyForecastAsync(
        WeatherApiProfile profile,
        CancellationToken cancellationToken = default)
    {
        var (lat, lon) = GetCoordinates();
        var days = Math.Clamp(_settings.ForecastDays, 1, 10);
        return GetAsync<DailyForecastResponse>(
            profile,
            $"/weather/v1/daily/{lat}/{lon}",
            new[]
            {
                new KeyValuePair<string, string>("days", days.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("localTime", "true")
            },
            cancellationToken);
    }

    /// <summary>
    /// 获取正在生效的天气预警（可选服务，未订阅时由调用方忽略错误）。
    /// </summary>
    public Task<WeatherAlertResponse> GetWeatherAlertsAsync(
        WeatherApiProfile profile,
        CancellationToken cancellationToken = default)
    {
        var (lat, lon) = GetCoordinates();
        return GetAsync<WeatherAlertResponse>(
            profile,
            $"/weatheralert/v1/current/{lat}/{lon}",
            new[] { new KeyValuePair<string, string>("localTime", "true") },
            cancellationToken);
    }

    /// <summary>
    /// 获取分钟级降水（可选服务，仅中国地区支持）。
    /// </summary>
    public Task<MinutelyPrecipitationResponse> GetMinutelyPrecipitationAsync(
        WeatherApiProfile profile,
        CancellationToken cancellationToken = default)
    {
        var (lat, lon) = GetCoordinates();
        return GetAsync<MinutelyPrecipitationResponse>(
            profile,
            "/v7/minutely/5m",
            new[] { new KeyValuePair<string, string>("location", $"{lon},{lat}") },
            cancellationToken);
    }

    /// <summary>
    /// 获取实时空气质量（可选服务，需要开通空气质量 API）。
    /// </summary>
    public Task<AirQualityResponse> GetAirQualityAsync(
        WeatherApiProfile profile,
        CancellationToken cancellationToken = default)
    {
        var (lat, lon) = GetCoordinates();
        return GetAsync<AirQualityResponse>(
            profile,
            "/v7/air/now",
            new[] { new KeyValuePair<string, string>("location", $"{lon},{lat}") },
            cancellationToken);
    }

    /// <summary>
    /// 城市/坐标搜索，用于设置页面快速填写经纬度。
    /// </summary>
    public Task<CityLookupResponse> LookupCityAsync(
        WeatherApiProfile profile,
        string keyword,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            throw new QWeatherException("请输入城市名称或经纬度。");

        return GetAsync<CityLookupResponse>(
            profile,
            "/geo/v2/city/lookup",
            new[]
            {
                new KeyValuePair<string, string>("location", keyword.Trim()),
                new KeyValuePair<string, string>("number", "10")
            },
            cancellationToken);
    }

    private async Task<T> GetAsync<T>(
        WeatherApiProfile profile,
        string path,
        IEnumerable<KeyValuePair<string, string>>? query = null,
        CancellationToken cancellationToken = default)
    {
        var host = NormalizeHost(profile.ApiHost);
        if (string.IsNullOrWhiteSpace(host))
            throw new QWeatherException($"API「{profile.Name}」未配置 API Host，请在插件设置中填写控制台显示的 API Host。");

        var builder = new UriBuilder("https", host)
        {
            Path = path,
            Port = -1
        };
        var queryParameters = new List<KeyValuePair<string, string>>();
        if (query is not null)
            queryParameters.AddRange(query);
        if (!string.IsNullOrWhiteSpace(_settings.Language))
            queryParameters.Add(new KeyValuePair<string, string>("lang", _settings.Language.Trim()));
        builder.Query = string.Join("&", queryParameters.Select(p =>
            $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));

        using var request = new HttpRequestMessage(HttpMethod.Get, builder.Uri);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));
        request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("deflate"));

        if (profile.AuthMode == QWeatherAuthMode.Jwt)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _tokenProvider.GetToken(profile));
        }
        else
        {
            if (string.IsNullOrWhiteSpace(profile.ApiKey))
                throw new QWeatherAuthException($"API「{profile.Name}」的 API KEY 未填写。");
            request.Headers.TryAddWithoutValidation("X-QW-Api-Key", profile.ApiKey.Trim());
        }

        using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var (code, message) = TryReadError(content);
            throw new QWeatherException(
                $"和风天气请求失败（{(int)response.StatusCode}）：{message ?? response.ReasonPhrase}",
                code,
                response.StatusCode);
        }

        // 部分接口（如 GeoAPI）在 HTTP 200 时仍通过 code 字段返回业务错误。
        try
        {
            using var document = JsonDocument.Parse(content);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("code", out var codeElement) &&
                codeElement.ValueKind == JsonValueKind.String)
            {
                var code = codeElement.GetString();
                if (!string.IsNullOrEmpty(code) && code != "200")
                {
                    var message = document.RootElement.TryGetProperty("message", out var messageElement)
                                  && messageElement.ValueKind == JsonValueKind.String
                        ? messageElement.GetString()
                        : null;
                    throw new QWeatherException($"和风天气返回错误（{code}）：{message}", code, response.StatusCode);
                }
            }
        }
        catch (JsonException ex)
        {
            throw new QWeatherException("解析和风天气响应失败。", ex);
        }

        try
        {
            return JsonSerializer.Deserialize<T>(content, JsonOptions)
                   ?? throw new QWeatherException("和风天气返回了空响应。");
        }
        catch (JsonException ex)
        {
            throw new QWeatherException("解析和风天气响应失败。", ex);
        }
    }

    private (string Lat, string Lon) GetCoordinates()
    {
        if (!double.TryParse(_settings.Latitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var lat) ||
            !double.TryParse(_settings.Longitude, NumberStyles.Float, CultureInfo.InvariantCulture, out var lon) ||
            lat is < -90 or > 90 || lon is < -180 or > 180)
        {
            throw new QWeatherException("经纬度配置无效，请检查插件设置。");
        }

        return (
            Math.Round(lat, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture),
            Math.Round(lon, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture));
    }

    private static string NormalizeHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return string.Empty;

        var value = host.Trim();
        if (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            value = value[8..];
        else if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            value = value[7..];

        var slash = value.IndexOf('/');
        if (slash >= 0)
            value = value[..slash];

        return value.Trim().TrimEnd('/');
    }

    private static (string? Code, string? Message) TryReadError(string content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;
            var code = root.TryGetProperty("code", out var codeElement) && codeElement.ValueKind == JsonValueKind.String
                ? codeElement.GetString()
                : null;
            var message = root.TryGetProperty("message", out var messageElement) && messageElement.ValueKind == JsonValueKind.String
                ? messageElement.GetString()
                : root.TryGetProperty("reason", out var reasonElement) && reasonElement.ValueKind == JsonValueKind.String
                    ? reasonElement.GetString()
                    : null;
            if (string.IsNullOrWhiteSpace(message) && content.Length > 0)
                message = content.Length > 500 ? content[..500] + "…" : content;
            return (code, message);
        }
        catch (JsonException)
        {
            return (null, content.Length > 500 ? content[..500] + "…" : content);
        }
    }
}
