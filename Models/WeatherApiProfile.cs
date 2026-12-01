using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ClassIslandWeather.Models;

/// <summary>
/// 一个和风天气 API 端点。一个帐号对应一个 API Host，因此凭据也随端点保存。
/// </summary>
public class WeatherApiProfile : INotifyPropertyChanged
{
    private string _id = Guid.NewGuid().ToString("N");
    private string _name = "和风天气 API";
    private WeatherProviderKind _providerKind = WeatherProviderKind.QWeather;
    private string _apiHost = string.Empty;
    private QWeatherAuthMode _authMode = QWeatherAuthMode.Jwt;
    private string _apiKey = string.Empty;
    private string _jwtKeyId = string.Empty;
    private string _jwtDeveloperId = string.Empty;
    private string _jwtProjectId = string.Empty;
    private string _jwtPrivateKeyPem = string.Empty;
    private int _jwtLifetimeSeconds = 900;
    private bool _isEnabled = true;
    private int _priority;
    private double _averageLatencyMs;

    /// <summary>内部唯一标识，用于 JWT 缓存与运行时统计。</summary>
    public string Id
    {
        get => _id;
        set => SetProperty(ref _id, value);
    }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    /// <summary>该端点属于哪个天气提供商。</summary>
    public WeatherProviderKind ProviderKind
    {
        get => _providerKind;
        set
        {
            if (SetProperty(ref _providerKind, value))
                OnPropertyChanged(nameof(ProviderName));
        }
    }

    /// <summary>提供商显示名称，供设置页列表展示。</summary>
    public string ProviderName => WeatherProviderCatalog.Get(ProviderKind).Name;

    /// <summary>该 API 对应的和风天气 API Host，例如 abcxyz.qweatherapi.com。</summary>
    public string ApiHost
    {
        get => _apiHost;
        set => SetProperty(ref _apiHost, value);
    }

    public QWeatherAuthMode AuthMode
    {
        get => _authMode;
        set => SetProperty(ref _authMode, value);
    }

    public string ApiKey
    {
        get => _apiKey;
        set => SetProperty(ref _apiKey, value);
    }

    public string JwtKeyId
    {
        get => _jwtKeyId;
        set => SetProperty(ref _jwtKeyId, value);
    }

    public string JwtDeveloperId
    {
        get => _jwtDeveloperId;
        set => SetProperty(ref _jwtDeveloperId, value);
    }

    public string JwtProjectId
    {
        get => _jwtProjectId;
        set => SetProperty(ref _jwtProjectId, value);
    }

    public string JwtPrivateKeyPem
    {
        get => _jwtPrivateKeyPem;
        set => SetProperty(ref _jwtPrivateKeyPem, value);
    }

    public int JwtLifetimeSeconds
    {
        get => _jwtLifetimeSeconds;
        set => SetProperty(ref _jwtLifetimeSeconds, value);
    }

    /// <summary>是否参与天气请求。</summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetProperty(ref _isEnabled, value);
    }

    /// <summary>手动优先级，数字越小越优先；智能排序作为同分时的兜底顺序。</summary>
    public int Priority
    {
        get => _priority;
        set => SetProperty(ref _priority, value);
    }

    /// <summary>最近成功请求的指数移动平均延迟（毫秒），供智能排序使用。</summary>
    public double AverageLatencyMs
    {
        get => _averageLatencyMs;
        set => SetProperty(ref _averageLatencyMs, value);
    }

    [JsonIgnore]
    public int SuccessCount { get; private set; }

    [JsonIgnore]
    public int FailureCount { get; private set; }

    [JsonIgnore]
    public int ConsecutiveFailures { get; private set; }

    [JsonIgnore]
    public string? LastError { get; private set; }

    public void ReportSuccess(double latencyMs)
    {
        SuccessCount++;
        ConsecutiveFailures = 0;
        LastError = null;
        AverageLatencyMs = AverageLatencyMs <= 0
            ? latencyMs
            : AverageLatencyMs * 0.7 + latencyMs * 0.3;
    }

    public void ReportFailure(string? error)
    {
        FailureCount++;
        ConsecutiveFailures++;
        LastError = error;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
