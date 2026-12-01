using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using ClassIslandWeather.Models;

namespace ClassIslandWeather.Services;

/// <summary>
/// 一次天气刷新的结果快照。
/// </summary>
public sealed class WeatherSnapshot
{
    public CurrentWeatherResponse? Current { get; init; }

    public IReadOnlyList<DailyForecast>? Forecasts { get; init; }

    public IReadOnlyList<WeatherAlert>? Alerts { get; init; }

    public MinutelyPrecipitationResponse? Minutely { get; init; }

    public AirQualityNow? AirQuality { get; init; }

    public string? CityName { get; init; }

    public string? ApiProfileId { get; init; }

    public string? ApiProfileName { get; init; }

    public double ApiLatencyMs { get; init; }

    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>
    /// 刷新失败时的错误信息；为 null 表示刷新成功。
    /// </summary>
    public string? ErrorMessage { get; init; }

    public bool IsSuccess => ErrorMessage is null;
}

/// <summary>
/// 定时拉取并缓存天气数据，供组件订阅。
/// 支持多个天气提供商和多个 API 端点：提供商只能手动切换；同一提供商内按优先级或延迟排序，失败时自动切换下一个端点。
/// </summary>
public sealed class WeatherService : IDisposable
{
    private readonly WeatherProviderClient _client;
    private readonly PluginSettings _settings;
    private readonly SpeedTestThrottle _speedTestThrottle;
    private readonly object _sync = new();
    private readonly Dictionary<object, (bool Alerts, bool Minutely, bool AirQuality)> _optionalRequests = new();
    private Timer? _timer;
    private bool _needAlerts;
    private bool _needMinutely;
    private bool _needAirQuality;
    private bool _disposed;
    private int _refreshGeneration;

    public WeatherService(WeatherProviderClient client, PluginSettings settings, SpeedTestThrottle speedTestThrottle)
    {
        _client = client;
        _settings = settings;
        _speedTestThrottle = speedTestThrottle;
        _settings.PropertyChanged += OnSettingsChanged;
        AttachProfileNotifications();
        Start();
    }

    /// <summary>
    /// 最近一次成功或失败的结果。
    /// </summary>
    public WeatherSnapshot? Current { get; private set; }

    public event EventHandler<WeatherSnapshot>? Updated;

    /// <summary>
    /// 组件声明自己需要的可选数据。只有至少有一个组件需要时才会调用对应的付费接口。
    /// </summary>
    public void SetOptionalDataRequests(object subscriber, bool alerts, bool minutely, bool airQuality)
    {
        bool shouldRefresh;
        lock (_sync)
        {
            if (_disposed)
                return;

            var previousAlerts = _needAlerts;
            var previousMinutely = _needMinutely;
            var previousAirQuality = _needAirQuality;
            _optionalRequests[subscriber] = (alerts, minutely, airQuality);
            _needAlerts = _optionalRequests.Values.Any(x => x.Alerts);
            _needMinutely = _optionalRequests.Values.Any(x => x.Minutely);
            _needAirQuality = _optionalRequests.Values.Any(x => x.AirQuality);
            shouldRefresh =
                (_needAlerts && (!previousAlerts || Current?.Alerts is null)) ||
                (_needMinutely && (!previousMinutely || Current?.Minutely is null)) ||
                (_needAirQuality && (!previousAirQuality || Current?.AirQuality is null));
        }

        if (shouldRefresh)
            _ = RefreshAsync();
    }

    public void RemoveOptionalDataSubscriber(object subscriber)
    {
        lock (_sync)
        {
            if (!_optionalRequests.Remove(subscriber))
                return;
            _needAlerts = _optionalRequests.Values.Any(x => x.Alerts);
            _needMinutely = _optionalRequests.Values.Any(x => x.Minutely);
        }
    }

    /// <summary>
    /// 返回当前排序后的可用 API 列表。
    /// </summary>
    public IReadOnlyList<WeatherApiProfile> GetOrderedProfiles()
    {
        var profiles = (_settings.ApiProfiles ?? new())
            .Where(p => p.ProviderKind == _settings.ActiveProvider && p.IsEnabled)
            .Where(p => p.ProviderKind != WeatherProviderKind.QWeather ||
                        !string.IsNullOrWhiteSpace(p.ApiHost))
            .ToList();

        if (profiles.Count == 0)
            return Array.Empty<WeatherApiProfile>();

        // 失败的 API 自动排到健康 API 后面，避免每次刷新都先撞同一个不可用端点。
        if (_settings.ApiSortMode == WeatherApiSortMode.Priority)
        {
            return profiles
                .OrderBy(p => p.ConsecutiveFailures)
                .ThenBy(p => p.Priority)
                .ThenBy(p => p.Name, StringComparer.CurrentCulture)
                .ToList();
        }

        // 同一提供商内部只按延迟排序，不再考虑社区信用度。
        return profiles
            .OrderBy(p => p.ConsecutiveFailures)
            .ThenBy(p => p.AverageLatencyMs > 0 ? p.AverageLatencyMs : double.MaxValue)
            .ThenBy(p => p.Priority)
            .ThenBy(p => p.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    /// <summary>
    /// 对所有已启用 API（包含不同提供商）执行一次轻量测速。
    /// 只更新延迟统计，不会自动切换当前提供商或当前接口。
    /// </summary>
    public async Task<IReadOnlyList<WeatherApiProfile>> TestAllApisAsync(
        CancellationToken cancellationToken = default)
    {
        if (!_speedTestThrottle.TryBegin(out var remaining, out var alreadyRunning))
            throw new InvalidOperationException(SpeedTestThrottle.BuildLimitMessage(remaining, alreadyRunning));

        try
        {
            var profiles = (_settings.ApiProfiles ?? new())
                .Where(p => p.IsEnabled)
                .ToList();

            var tasks = profiles.Select(async profile =>
            {
                try
                {
                    var stopwatch = Stopwatch.StartNew();
                    await _client.GetWeatherAsync(profile, false, false, false, cancellationToken)
                        .ConfigureAwait(false);
                    stopwatch.Stop();
                    profile.ReportSuccess(stopwatch.Elapsed.TotalMilliseconds);
                }
                catch (Exception ex)
                {
                    profile.ReportFailure(ex.Message);
                }
            });

            await Task.WhenAll(tasks).ConfigureAwait(false);
            return profiles
                .OrderBy(p => p.ConsecutiveFailures)
                .ThenBy(p => p.AverageLatencyMs > 0 ? p.AverageLatencyMs : double.MaxValue)
                .ThenBy(p => p.ProviderKind)
                .ThenBy(p => p.Priority)
                .ToList();
        }
        finally
        {
            _speedTestThrottle.Complete();
        }
    }

    /// <summary>
    /// 设置页搜索城市时优先使用的 API；没有可用端点时返回 null。
    /// </summary>
    public WeatherApiProfile? GetPreferredProfile() => GetOrderedProfiles().FirstOrDefault();


    /// <summary>
    /// 启动定时刷新。
    /// </summary>
    public void Start()
    {
        if (_disposed)
            return;

        _ = RefreshAsync();
        ResetTimer();
    }

    /// <summary>
    /// 强制刷新一次。优先使用排序后的第一个 API，失败时自动尝试下一个。
    /// </summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        bool needAlerts;
        bool needMinutely;
        bool needAirQuality;
        lock (_sync)
        {
            needAlerts = _needAlerts;
            needMinutely = _needMinutely;
            needAirQuality = _needAirQuality;
        }

        var generation = Volatile.Read(ref _refreshGeneration);
        var profiles = GetOrderedProfiles();
        WeatherSnapshot? success = null;
        string? lastError = profiles.Count == 0
            ? $"当前提供商「{WeatherProviderCatalog.Get(_settings.ActiveProvider).Name}」没有启用的 API，请先添加并启用一个 API。"
            : null;

        var provider = WeatherProviderCatalog.Get(_settings.ActiveProvider);
        var requestAlerts = needAlerts && provider.Capabilities.HasFlag(WeatherDataCapability.Alerts);
        var requestMinutely = needMinutely && provider.Capabilities.HasFlag(WeatherDataCapability.Minutely);
        var requestAirQuality = needAirQuality && provider.Capabilities.HasFlag(WeatherDataCapability.AirQuality);

        foreach (var profile in profiles)
        {
            try
            {
                var stopwatch = Stopwatch.StartNew();
                var result = await _client.GetWeatherAsync(
                    profile, requestAlerts, requestMinutely, requestAirQuality, cancellationToken).ConfigureAwait(false);
                stopwatch.Stop();

                if (result.Current is null)
                    throw new QWeatherException($"API「{profile.Name}」未返回实时天气。");

                profile.ReportSuccess(stopwatch.Elapsed.TotalMilliseconds);
                success = new WeatherSnapshot
                {
                    Current = result.Current,
                    Forecasts = result.Daily?.Days,
                    Alerts = result.Alerts?.Alerts,
                    Minutely = result.Minutely,
                    AirQuality = result.AirQuality,
                    CityName = _settings.CityName,
                    ApiProfileId = profile.Id,
                    ApiProfileName = profile.Name,
                    ApiLatencyMs = stopwatch.Elapsed.TotalMilliseconds,
                    UpdatedAt = DateTimeOffset.Now
                };
                break;
            }
            catch (Exception ex)
            {
                profile.ReportFailure(ex.Message);
                lastError = $"API「{profile.Name}」请求失败：{ex.Message}";
            }
        }

        WeatherSnapshot snapshot;
        if (success is not null)
        {
            snapshot = success;
        }
        else
        {
            snapshot = new WeatherSnapshot
            {
                Current = Current?.Current,
                Forecasts = Current?.Forecasts,
                Alerts = Current?.Alerts,
                Minutely = Current?.Minutely,
                AirQuality = Current?.AirQuality,
                CityName = _settings.CityName,
                ApiProfileId = Current?.ApiProfileId,
                ApiProfileName = Current?.ApiProfileName,
                ApiLatencyMs = Current?.ApiLatencyMs ?? 0,
                UpdatedAt = DateTimeOffset.Now,
                ErrorMessage = lastError ?? "没有可用的 API。"
            };
        }

        lock (_sync)
        {
            if (_disposed || generation != _refreshGeneration)
                return;
            Current = snapshot;
        }

        Updated?.Invoke(this, snapshot);
    }

    /// <summary>
    /// 预警和分钟级降水是可选服务，未订阅或请求失败时忽略，不影响主要天气数据。
    /// </summary>
    private static async Task<T?> FetchOptionalAsync<T>(Func<Task<T>> factory) where T : class
    {
        try
        {
            return await factory().ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    private void AttachProfileNotifications()
    {
        if (_settings.ApiProfiles is null)
            return;

        _settings.ApiProfiles.CollectionChanged += OnApiProfilesChanged;
        foreach (var profile in _settings.ApiProfiles)
            profile.PropertyChanged += OnApiProfileChanged;
    }

    private void OnApiProfilesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (WeatherApiProfile profile in e.OldItems)
                profile.PropertyChanged -= OnApiProfileChanged;
        }

        if (e.NewItems is not null)
        {
            foreach (WeatherApiProfile profile in e.NewItems)
                profile.PropertyChanged += OnApiProfileChanged;
        }

        ResetTimer();
    }

    private void OnApiProfileChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WeatherApiProfile.ApiHost) or
            nameof(WeatherApiProfile.ProviderKind) or
            nameof(WeatherApiProfile.AuthMode) or
            nameof(WeatherApiProfile.ApiKey) or
            nameof(WeatherApiProfile.JwtKeyId) or
            nameof(WeatherApiProfile.JwtDeveloperId) or
            nameof(WeatherApiProfile.JwtProjectId) or
            nameof(WeatherApiProfile.JwtPrivateKeyPem) or
            nameof(WeatherApiProfile.JwtLifetimeSeconds) or
            nameof(WeatherApiProfile.IsEnabled) or
            nameof(WeatherApiProfile.Priority))
        {
            ResetTimer();
        }
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PluginSettings.ActiveProvider))
        {
            Interlocked.Increment(ref _refreshGeneration);
            ResetTimer();
            _ = RefreshAsync();
            return;
        }

        if (e.PropertyName is nameof(PluginSettings.RefreshMinutes) or
            nameof(PluginSettings.ApiSortMode) or
            nameof(PluginSettings.Latitude) or
            nameof(PluginSettings.Longitude) or
            nameof(PluginSettings.Language) or
            nameof(PluginSettings.ForecastDays))
        {
            ResetTimer();
        }
    }

    private void ResetTimer()
    {
        if (_disposed)
            return;

        lock (_sync)
        {
            _timer?.Dispose();
            var minutes = Math.Clamp(_settings.RefreshMinutes, 1, 1440);
            var interval = TimeSpan.FromMinutes(minutes);
            _timer = new Timer(
                _ => _ = RefreshAsync(),
                null,
                interval,
                interval);
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;
            _disposed = true;
            _timer?.Dispose();
            _timer = null;
            _optionalRequests.Clear();
        }

        _settings.PropertyChanged -= OnSettingsChanged;
        if (_settings.ApiProfiles is not null)
        {
            _settings.ApiProfiles.CollectionChanged -= OnApiProfilesChanged;
            foreach (var profile in _settings.ApiProfiles)
                profile.PropertyChanged -= OnApiProfileChanged;
        }
    }
}
