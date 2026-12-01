namespace ClassIslandWeather.Models;

/// <summary>
/// 无认证连通性测试的结果。
/// </summary>
public sealed class ProviderReachabilityResult
{
    public string ProviderName { get; init; } = string.Empty;

    public string Endpoint { get; init; } = string.Empty;

    public bool IsReachable { get; init; }

    public double LatencyMs { get; init; }

    public string Status { get; init; } = string.Empty;

    public string LatencyText => IsReachable ? $"{LatencyMs:0} ms" : "--";

    public string StatusText => IsReachable ? $"可达 · {Status}" : $"不可达 · {Status}";
}
