using System.Diagnostics;
using System.Net.Http.Headers;
using ClassIslandWeather.Models;

namespace ClassIslandWeather.Services;

/// <summary>
/// 对每个支持的提供商执行不带认证的 HTTP 探测，只判断网络可达性与延迟。
/// 不发送 API Key、JWT 或任何认证查询参数。
/// </summary>
public sealed class ApiReachabilityTester
{
    private readonly PluginSettings _settings;
    private readonly SpeedTestThrottle _speedTestThrottle;

    public ApiReachabilityTester(PluginSettings settings, SpeedTestThrottle speedTestThrottle)
    {
        _settings = settings;
        _speedTestThrottle = speedTestThrottle;
    }

    public async Task<IReadOnlyList<ProviderReachabilityResult>> TestAllProvidersAsync(
        CancellationToken cancellationToken = default)
    {
        if (!_speedTestThrottle.TryBegin(out var remaining, out var alreadyRunning))
            throw new InvalidOperationException(SpeedTestThrottle.BuildLimitMessage(remaining, alreadyRunning));

        try
        {
            var results = new List<ProviderReachabilityResult>();
            foreach (var provider in WeatherProviderCatalog.All)
            {
                cancellationToken.ThrowIfCancellationRequested();
                results.Add(await ProbeAsync(provider, cancellationToken).ConfigureAwait(false));
            }
            return results;
        }
        finally
        {
            _speedTestThrottle.Complete();
        }
    }

    private async Task<ProviderReachabilityResult> ProbeAsync(
        WeatherProviderInfo provider,
        CancellationToken cancellationToken)
    {
        var endpoint = ResolveEndpoint(provider);
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return new ProviderReachabilityResult
            {
                ProviderName = provider.Name,
                Endpoint = "未配置",
                IsReachable = false,
                Status = "没有可测试的地址"
            };
        }

        using var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(8)
        };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("WeatherIsland", "1.0"));
        using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        var stopwatch = Stopwatch.StartNew();
        try
        {
            using var response = await client.SendAsync(
                request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            stopwatch.Stop();
            return new ProviderReachabilityResult
            {
                ProviderName = provider.Name,
                Endpoint = endpoint,
                IsReachable = true,
                LatencyMs = stopwatch.Elapsed.TotalMilliseconds,
                Status = $"HTTP {(int)response.StatusCode}"
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            return new ProviderReachabilityResult
            {
                ProviderName = provider.Name,
                Endpoint = endpoint,
                IsReachable = false,
                LatencyMs = stopwatch.Elapsed.TotalMilliseconds,
                Status = ex is TaskCanceledException ? "超时" : ex.Message
            };
        }
    }

    private string ResolveEndpoint(WeatherProviderInfo provider)
    {
        if (provider.Kind == WeatherProviderKind.QWeather)
        {
            var host = _settings.ApiProfiles?
                .FirstOrDefault(p => p.ProviderKind == WeatherProviderKind.QWeather &&
                                     !string.IsNullOrWhiteSpace(p.ApiHost))?
                .ApiHost;
            if (!string.IsNullOrWhiteSpace(host))
            {
                host = host.Trim();
                if (host.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    host = host[8..];
                else if (host.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                    host = host[7..];
                host = host.TrimEnd('/');
                return $"https://{host}/";
            }
        }

        return provider.ProbeUrl;
    }
}
