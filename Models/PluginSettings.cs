using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace ClassIslandWeather.Models;

/// <summary>
/// 和风天气认证方式。
/// </summary>
public enum QWeatherAuthMode
{
    /// <summary>
    /// 使用 API KEY 请求头认证。
    /// </summary>
    ApiKey,

    /// <summary>
    /// 使用 Ed25519 签名的 JWT 认证。
    /// </summary>
    Jwt
}

/// <summary>
/// 多 API 的排序方式。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WeatherApiSortMode
{
    /// <summary>按手填优先级从小到大排序。</summary>
    Priority,

    /// <summary>按社区信用度与实测延迟综合排序。</summary>
    Smart
}

/// <summary>
/// 插件配置。保存在插件配置目录下的 Settings.json。
/// </summary>
public class PluginSettings : INotifyPropertyChanged
{
    private string _apiHost = string.Empty;
    private QWeatherAuthMode _authMode = QWeatherAuthMode.Jwt;
    private string _apiKey = string.Empty;
    private string _jwtKeyId = string.Empty;
    private string _jwtDeveloperId = string.Empty;
    private string _jwtProjectId = string.Empty;
    private string _jwtPrivateKeyPem = string.Empty;
    private int _jwtLifetimeSeconds = 900;
    private string _cityName = "北京";
    private string _latitude = "39.92";
    private string _longitude = "116.41";
    private string _language = "zh";
    private int _refreshMinutes = 10;
    private int _forecastDays = 3;
    private string _weatherIconId = "classisland.weatherIcons.lucide";
    private WeatherApiSortMode _apiSortMode = WeatherApiSortMode.Smart;
    private WeatherProviderKind _activeProvider = WeatherProviderKind.QWeather;
    private string _blockedAlertKeywords = string.Empty;
    private bool _blockBlueAlerts;
    private bool _blockYellowAlerts;
    private bool _blockOrangeAlerts;
    private bool _blockRedAlerts;

    /// <summary>
    /// API Host，例如 abcxyz.qweatherapi.com。
    /// </summary>
    public string ApiHost
    {
        get => _apiHost;
        set => SetProperty(ref _apiHost, value);
    }

    /// <summary>
    /// 认证方式。
    /// </summary>
    public QWeatherAuthMode AuthMode
    {
        get => _authMode;
        set => SetProperty(ref _authMode, value);
    }

    /// <summary>
    /// API KEY 凭据。
    /// </summary>
    public string ApiKey
    {
        get => _apiKey;
        set => SetProperty(ref _apiKey, value);
    }

    /// <summary>
    /// JWT 凭据 ID（kid）。
    /// </summary>
    public string JwtKeyId
    {
        get => _jwtKeyId;
        set => SetProperty(ref _jwtKeyId, value);
    }

    /// <summary>
    /// 开发者 ID（iss）。
    /// </summary>
    public string JwtDeveloperId
    {
        get => _jwtDeveloperId;
        set => SetProperty(ref _jwtDeveloperId, value);
    }

    /// <summary>
    /// 项目 ID（sub）。
    /// </summary>
    public string JwtProjectId
    {
        get => _jwtProjectId;
        set => SetProperty(ref _jwtProjectId, value);
    }

    /// <summary>
    /// Ed25519 私钥（PKCS#8 PEM）内容，或指向私钥文件的路径（以 file: 开头）。
    /// </summary>
    public string JwtPrivateKeyPem
    {
        get => _jwtPrivateKeyPem;
        set => SetProperty(ref _jwtPrivateKeyPem, value);
    }

    /// <summary>
    /// JWT 有效期（秒），最大 86400。
    /// </summary>
    public int JwtLifetimeSeconds
    {
        get => _jwtLifetimeSeconds;
        set => SetProperty(ref _jwtLifetimeSeconds, value);
    }

    /// <summary>
    /// 显示在组件上的城市名称，仅用于展示。
    /// </summary>
    public string CityName
    {
        get => _cityName;
        set => SetProperty(ref _cityName, value);
    }

    /// <summary>
    /// 纬度，最多两位小数。
    /// </summary>
    public string Latitude
    {
        get => _latitude;
        set => SetProperty(ref _latitude, value);
    }

    /// <summary>
    /// 经度，最多两位小数。
    /// </summary>
    public string Longitude
    {
        get => _longitude;
        set => SetProperty(ref _longitude, value);
    }

    /// <summary>
    /// 和风天气多语言代码。
    /// </summary>
    public string Language
    {
        get => _language;
        set => SetProperty(ref _language, value);
    }

    /// <summary>
    /// 自动刷新间隔（分钟）。
    /// </summary>
    public int RefreshMinutes
    {
        get => _refreshMinutes;
        set => SetProperty(ref _refreshMinutes, value);
    }

    /// <summary>
    /// 预报天数（1-10）。
    /// </summary>
    public int ForecastDays
    {
        get => _forecastDays;
        set => SetProperty(ref _forecastDays, value);
    }

    /// <summary>显示天气信息时使用的图标集。默认 Lucide；纯文本时直接显示天气名称。</summary>
    public string WeatherIconId
    {
        get => _weatherIconId;
        set => SetProperty(ref _weatherIconId, value);
    }

    /// <summary>多个和风天气 API 端点。</summary>
    public ObservableCollection<WeatherApiProfile> ApiProfiles { get; set; } = new();

    /// <summary>API 选择顺序。</summary>
    public WeatherApiSortMode ApiSortMode
    {
        get => _apiSortMode;
        set => SetProperty(ref _apiSortMode, value);
    }

    /// <summary>
    /// 当前手动选择的天气提供商。提供商只允许手动切换，不会因请求失败自动换到其他提供商。
    /// </summary>
    public WeatherProviderKind ActiveProvider
    {
        get => _activeProvider;
        set => SetProperty(ref _activeProvider, value);
    }

    /// <summary>
    /// 将旧版单 API 配置迁移为第一个 API 端点。返回是否发生迁移。
    /// </summary>
    public bool EnsureApiProfiles()
    {
        if (ApiProfiles.Count > 0)
            return false;

        ApiProfiles.Add(new WeatherApiProfile
        {
            Name = "默认 API",
            ProviderKind = WeatherProviderKind.QWeather,
            ApiHost = ApiHost,
            AuthMode = AuthMode,
            ApiKey = ApiKey,
            JwtKeyId = JwtKeyId,
            JwtDeveloperId = JwtDeveloperId,
            JwtProjectId = JwtProjectId,
            JwtPrivateKeyPem = JwtPrivateKeyPem,
            JwtLifetimeSeconds = JwtLifetimeSeconds,
            IsEnabled = true,
            Priority = 0
        });
        return true;
    }

    /// <summary>
    /// 需要屏蔽的预警关键词，一行一条；也支持逗号、分号分隔。
    /// 匹配预警标题、描述、预警类型和发布单位，不区分大小写。
    /// </summary>
    public string BlockedAlertKeywords
    {
        get => _blockedAlertKeywords;
        set => SetProperty(ref _blockedAlertKeywords, value);
    }

    /// <summary>屏蔽蓝色预警。</summary>
    public bool BlockBlueAlerts
    {
        get => _blockBlueAlerts;
        set => SetProperty(ref _blockBlueAlerts, value);
    }

    /// <summary>屏蔽黄色预警。</summary>
    public bool BlockYellowAlerts
    {
        get => _blockYellowAlerts;
        set => SetProperty(ref _blockYellowAlerts, value);
    }

    /// <summary>屏蔽橙色预警。</summary>
    public bool BlockOrangeAlerts
    {
        get => _blockOrangeAlerts;
        set => SetProperty(ref _blockOrangeAlerts, value);
    }

    /// <summary>屏蔽红色预警。</summary>
    public bool BlockRedAlerts
    {
        get => _blockRedAlerts;
        set => SetProperty(ref _blockRedAlerts, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
